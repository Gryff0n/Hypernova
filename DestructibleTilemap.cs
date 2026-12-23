using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// À mettre sur un Tilemap (le même objet que TilemapCollider2D + CompositeCollider2D).
/// - Permet de détruire des tuiles dans un rayon (explosion de rocket).
/// - Après chaque destruction, les morceaux qui ne touchent plus le tilemap "Indestructible"
///   se détachent : gros morceaux = un seul objet physique, petits morceaux = simples débris.
/// - Un morceau détaché peut lui-même se couper en plusieurs morceaux.
/// </summary>
[RequireComponent(typeof(Tilemap))]
public class DestructibleTilemap : MonoBehaviour
{
    private static readonly Vector3Int[] Neighbors =
    {
        Vector3Int.right, Vector3Int.left, Vector3Int.up, Vector3Int.down
    };

    [Header("Anchor")]
    [Tooltip("Tilemap des murs indestructibles (bords de map). Un morceau en contact avec lui reste en place. " +
             "Doit être sous le même Grid que ce tilemap.")]
    [SerializeField] private Tilemap indestructibleTilemap;
    [Tooltip("Si un morceau dépasse cette taille (en tuiles), il est considéré comme ancré sans plus de calcul.")]
    [SerializeField] private int maxFloodSize = 1500;

    [Header("Detached Chunks")]
    [Tooltip("Désactive la détection de morceaux isolés")]
    [SerializeField] private bool detachOrphans = true;
    [Tooltip("Un morceau de cette taille ou moins n'a pas de corps physique : ses tuiles disparaissent (0 = tous tombent)")]
    [SerializeField] private int minChunkSize = 3;
    [Tooltip("VFX de débris instancié pour les petits morceaux (optionnel)")]
    [SerializeField] private GameObject smallDebrisVfxPrefab;
    [Tooltip("Vitesse d'éjection du morceau, à l'opposé de l'explosion")]
    [SerializeField] private float chunkPushSpeed = 3f;
    [Tooltip("Rotation initiale aléatoire max (degrés par seconde)")]
    [SerializeField] private float chunkSpinSpeed = 90f;
    [Tooltip("Durée de vie d'un morceau détaché en secondes (0 = jamais supprimé)")]
    [SerializeField] private float chunkLifetime = 5f;
    [SerializeField] private float chunkLinearDamping = 0.5f;
    [SerializeField] private float chunkAngularDamping = 0.5f;

    private Tilemap tilemap;
    private Rigidbody2D body;

    // Renseignés uniquement sur les morceaux détachés (créés par CreateChunk)
    private bool isChunk;
    private GameObject chunkRoot;

    // Buffers réutilisés pour éviter d'allouer à chaque explosion
    private readonly List<Vector3Int> cellsToClear = new List<Vector3Int>();
    private readonly HashSet<Vector3Int> seeds = new HashSet<Vector3Int>();
    private readonly HashSet<Vector3Int> visited = new HashSet<Vector3Int>();
    private readonly HashSet<Vector3Int> anchoredVisited = new HashSet<Vector3Int>();
    private readonly Stack<Vector3Int> stack = new Stack<Vector3Int>();
    private readonly List<Vector3Int> component = new List<Vector3Int>();

    private void Awake()
    {
        tilemap = GetComponent<Tilemap>();
        TryGetComponent(out body);
    }

    /// <summary>
    /// Supprime les tuiles dont le centre est à moins de <paramref name="radius"/> du point donné (coordonnées monde),
    /// puis détache les morceaux devenus isolés. Retourne le nombre de tuiles détruites par l'explosion.
    /// </summary>
    public int DestroyInRadius(Vector2 worldPoint, float radius)
    {
        cellsToClear.Clear();

        Vector3Int centerCell = tilemap.WorldToCell(worldPoint);

        // Taille d'une cellule en unités monde (tient compte de l'échelle du Grid)
        Vector3 cellWorldSize = Vector3.Scale(tilemap.cellSize, tilemap.transform.lossyScale);
        float smallestCell = Mathf.Min(Mathf.Abs(cellWorldSize.x), Mathf.Abs(cellWorldSize.y));
        int cellRadius = Mathf.CeilToInt(radius / smallestCell);

        float sqrRadius = radius * radius;

        for (int x = -cellRadius; x <= cellRadius; x++)
        {
            for (int y = -cellRadius; y <= cellRadius; y++)
            {
                Vector3Int cell = centerCell + new Vector3Int(x, y, 0);
                if (!tilemap.HasTile(cell)) continue;

                // La cellule touchée directement est toujours détruite, même avec un très petit rayon
                bool isCenterCell = x == 0 && y == 0;
                Vector2 cellCenter = tilemap.GetCellCenterWorld(cell);

                if (isCenterCell || (cellCenter - worldPoint).sqrMagnitude <= sqrRadius)
                    cellsToClear.Add(cell);
            }
        }

        if (cellsToClear.Count == 0) return 0;

        // Un seul appel groupé : le CompositeCollider2D ne se régénère qu'une fois
        tilemap.SetTiles(cellsToClear.ToArray(), new TileBase[cellsToClear.Count]);

        int destroyedCount = cellsToClear.Count;

        if (detachOrphans)
            DetachOrphans(worldPoint);

        return destroyedCount;
    }

    // ------------------------------------------------------------------
    // Détection des morceaux isolés
    // ------------------------------------------------------------------

    private void DetachOrphans(Vector2 explosionPoint)
    {
        seeds.Clear();
        visited.Clear();
        anchoredVisited.Clear();

        // On ne part que des tuiles voisines du trou : pas besoin d'analyser toute la carte
        foreach (Vector3Int cleared in cellsToClear)
        {
            foreach (Vector3Int dir in Neighbors)
            {
                Vector3Int neighbor = cleared + dir;
                if (tilemap.HasTile(neighbor))
                    seeds.Add(neighbor);
            }
        }

        // Un morceau déjà détaché n'a plus d'ancre : on le découpe simplement en morceaux connexes
        if (isChunk)
        {
            SplitChunk(explosionPoint);
            return;
        }

        foreach (Vector3Int seed in seeds)
        {
            if (visited.Contains(seed)) continue;

            bool anchored = FloodFill(seed);
            if (!anchored)
                DetachChunk(component, explosionPoint);
        }
    }

    /// <summary>
    /// Remplit la liste "component" avec le morceau connexe contenant <paramref name="start"/>.
    /// Retourne true s'il est ancré (touche le tilemap indestructible, ou est trop gros pour être analysé).
    /// </summary>
    private bool FloodFill(Vector3Int start)
    {
        component.Clear();
        stack.Clear();

        stack.Push(start);
        visited.Add(start);
        component.Add(start);

        bool anchored = false;

        while (stack.Count > 0 && !anchored)
        {
            Vector3Int cell = stack.Pop();

            foreach (Vector3Int dir in Neighbors)
            {
                Vector3Int neighbor = cell + dir;

                // Contact avec un mur indestructible : ancré
                if (indestructibleTilemap != null && indestructibleTilemap.HasTile(neighbor))
                {
                    anchored = true;
                    break;
                }

                if (!tilemap.HasTile(neighbor)) continue;

                // Contact avec un morceau déjà reconnu comme ancré : ancré aussi
                if (anchoredVisited.Contains(neighbor))
                {
                    anchored = true;
                    break;
                }

                if (!visited.Add(neighbor)) continue;

                component.Add(neighbor);
                stack.Push(neighbor);
            }

            // Morceau énorme : on le considère comme faisant partie de la carte
            if (component.Count > maxFloodSize)
                anchored = true;
        }

        if (anchored)
        {
            foreach (Vector3Int cell in component)
                anchoredVisited.Add(cell);
        }

        return anchored;
    }

    // ------------------------------------------------------------------
    // Découpe d'un morceau déjà détaché
    // ------------------------------------------------------------------

    private void SplitChunk(Vector2 explosionPoint)
    {
        // Plus aucune tuile : le morceau a été entièrement détruit
        if (tilemap.GetUsedTilesCount() == 0)
        {
            DestroyChunk();
            return;
        }

        List<List<Vector3Int>> pieces = new List<List<Vector3Int>>();

        foreach (Vector3Int seed in seeds)
        {
            if (visited.Contains(seed)) continue;

            List<Vector3Int> piece = new List<Vector3Int>();
            CollectPiece(seed, piece);
            pieces.Add(piece);
        }

        if (pieces.Count == 0) return;

        // Le plus gros morceau reste dans l'objet actuel, les autres deviennent de nouveaux morceaux
        int largest = 0;
        for (int i = 1; i < pieces.Count; i++)
        {
            if (pieces[i].Count > pieces[largest].Count)
                largest = i;
        }

        for (int i = 0; i < pieces.Count; i++)
        {
            if (i != largest)
                DetachChunk(pieces[i], explosionPoint);
        }

        // Si ce qui reste est trop petit, tout devient débris
        if (pieces[largest].Count <= minChunkSize)
        {
            DetachChunk(pieces[largest], explosionPoint);
            DestroyChunk();
        }
    }

    /// <summary>Remplit "result" avec le morceau connexe contenant <paramref name="start"/> (sans notion d'ancrage).</summary>
    private void CollectPiece(Vector3Int start, List<Vector3Int> result)
    {
        stack.Clear();

        stack.Push(start);
        visited.Add(start);
        result.Add(start);

        while (stack.Count > 0)
        {
            Vector3Int cell = stack.Pop();

            foreach (Vector3Int dir in Neighbors)
            {
                Vector3Int neighbor = cell + dir;

                if (!tilemap.HasTile(neighbor)) continue;
                if (!visited.Add(neighbor)) continue;

                result.Add(neighbor);
                stack.Push(neighbor);
            }
        }
    }

    private void DestroyChunk()
    {
        if (chunkRoot != null)
            Destroy(chunkRoot);
    }

    // ------------------------------------------------------------------
    // Détachement
    // ------------------------------------------------------------------

    private void DetachChunk(List<Vector3Int> cells, Vector2 explosionPoint)
    {
        int count = cells.Count;
        Vector3Int[] positions = cells.ToArray();
        TileBase[] tiles = new TileBase[count];
        Vector2 center = Vector2.zero;

        for (int i = 0; i < count; i++)
        {
            tiles[i] = tilemap.GetTile(positions[i]);
            center += (Vector2)tilemap.GetCellCenterWorld(positions[i]);
        }
        center /= count;

        // Retire le morceau du tilemap d'origine (un seul appel groupé)
        tilemap.SetTiles(positions, new TileBase[count]);

        // Petit morceau : pas de corps physique, juste un effet de débris
        if (count <= minChunkSize)
        {
            if (smallDebrisVfxPrefab != null)
                Instantiate(smallDebrisVfxPrefab, center, Quaternion.identity);
            return;
        }

        CreateChunk(positions, tiles, center, explosionPoint);
    }

    /// <summary>
    /// Crée UN seul objet physique pour tout le morceau, quelle que soit sa taille.
    /// Hiérarchie : racine (Grid, mêmes réglages que l'original) > Tilemap + Rigidbody2D + colliders.
    /// </summary>
    private void CreateChunk(Vector3Int[] positions, TileBase[] tiles, Vector2 center, Vector2 explosionPoint)
    {
        Grid sourceGrid = tilemap.layoutGrid;

        // Racine : reproduit le Grid d'origine pour que les coordonnées de cellules restent identiques
        GameObject root = new GameObject("Detached Chunk");
        root.transform.SetPositionAndRotation(sourceGrid.transform.position, sourceGrid.transform.rotation);
        root.transform.localScale = sourceGrid.transform.lossyScale;

        Grid grid = root.AddComponent<Grid>();
        grid.cellSize = sourceGrid.cellSize;
        grid.cellGap = sourceGrid.cellGap;
        grid.cellLayout = sourceGrid.cellLayout;
        grid.cellSwizzle = sourceGrid.cellSwizzle;

        // Objet portant le tilemap et la physique.
        // Si le morceau d'origine s'est déplacé/tourné, on reprend sa position pour que les tuiles ne bougent pas.
        GameObject chunkObject = new GameObject("Chunk Tilemap");
        chunkObject.transform.SetParent(root.transform, false);
        chunkObject.transform.SetLocalPositionAndRotation(tilemap.transform.localPosition, tilemap.transform.localRotation);
        chunkObject.layer = gameObject.layer;

        Tilemap chunkTilemap = chunkObject.AddComponent<Tilemap>();
        chunkTilemap.tileAnchor = tilemap.tileAnchor;

        TilemapRenderer chunkRenderer = chunkObject.AddComponent<TilemapRenderer>();
        TilemapRenderer sourceRenderer = GetComponent<TilemapRenderer>();
        if (sourceRenderer != null)
        {
            chunkRenderer.sortingLayerID = sourceRenderer.sortingLayerID;
            chunkRenderer.sortingOrder = sourceRenderer.sortingOrder;
            chunkRenderer.sharedMaterial = sourceRenderer.sharedMaterial;
        }

        Rigidbody2D chunkBody = chunkObject.AddComponent<Rigidbody2D>();
        chunkBody.bodyType = RigidbodyType2D.Dynamic;
        chunkBody.gravityScale = 0f; // top-down
        chunkBody.linearDamping = chunkLinearDamping;
        chunkBody.angularDamping = chunkAngularDamping;

        CompositeCollider2D composite = chunkObject.AddComponent<CompositeCollider2D>();
        composite.geometryType = CompositeCollider2D.GeometryType.Polygons;

        TilemapCollider2D tilemapCollider = chunkObject.AddComponent<TilemapCollider2D>();
        tilemapCollider.compositeOperation = Collider2D.CompositeOperation.Merge;

        chunkTilemap.SetTiles(positions, tiles);

        // Le morceau reste destructible et peut lui-même se couper en plusieurs morceaux.
        // On lui recopie les réglages (les champs sérialisés ne sont pas hérités automatiquement).
        DestructibleTilemap chunkDestructible = chunkObject.AddComponent<DestructibleTilemap>();
        chunkDestructible.isChunk = true;
        chunkDestructible.chunkRoot = root;
        chunkDestructible.detachOrphans = true;
        chunkDestructible.minChunkSize = minChunkSize;
        chunkDestructible.smallDebrisVfxPrefab = smallDebrisVfxPrefab;
        chunkDestructible.chunkPushSpeed = chunkPushSpeed;
        chunkDestructible.chunkSpinSpeed = chunkSpinSpeed;
        chunkDestructible.chunkLifetime = chunkLifetime;
        chunkDestructible.chunkLinearDamping = chunkLinearDamping;
        chunkDestructible.chunkAngularDamping = chunkAngularDamping;

        // Si le morceau d'origine était déjà en mouvement, le nouveau part avec sa vitesse
        Vector2 inheritedVelocity = Vector2.zero;
        float inheritedAngularVelocity = 0f;
        if (isChunk && body != null)
        {
            inheritedVelocity = body.GetPointVelocity(center);
            inheritedAngularVelocity = body.angularVelocity;
        }

        // Éjection à l'opposé de l'explosion + rotation aléatoire
        Vector2 pushDirection = center - explosionPoint;
        pushDirection = pushDirection.sqrMagnitude > 0.0001f ? pushDirection.normalized : Random.insideUnitCircle.normalized;

        chunkBody.linearVelocity = inheritedVelocity + pushDirection * chunkPushSpeed;
        chunkBody.angularVelocity = inheritedAngularVelocity + Random.Range(-chunkSpinSpeed, chunkSpinSpeed);

        if (chunkLifetime > 0f)
            Destroy(root, chunkLifetime);
    }
}