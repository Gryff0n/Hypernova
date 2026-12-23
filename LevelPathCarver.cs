using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// Sur un prefab avec un LineRenderer : on place des points de contrôle, on les transforme
/// en courbe (Catmull-Rom) et on creuse les tiles du tilemap "indestructible" sous le tracé.
/// Le carve est non destructif : les tiles retirées sont mémorisées, donc en modifiant la
/// courbe puis en relançant Carve(), les zones qui ne sont plus sous la courbe sont rebouchées
/// et les nouvelles zones sont creusées.
/// </summary>
[RequireComponent(typeof(LineRenderer))]
public class LevelPathCarver : MonoBehaviour
{
    [Serializable]
    public struct ControlPoint
    {
        public Vector3 position;     // espace local du prefab
        [Min(0.1f)] public float width; // largeur du chemin à ce point (unités monde)
    }

    [Serializable]
    struct CarvedCell
    {
        public Vector3Int cell;
        public TileBase tile; // tile d'origine, pour pouvoir la remettre
    }

    public struct Sample
    {
        public Vector3 localPos;
        public float width;
    }

    [Header("Cible")]
    public Tilemap indestructible;

    [Header("Courbe")]
    public List<ControlPoint> points = new List<ControlPoint>();
    public bool closed;
    [Range(2, 32)] public int minSubdivisions = 8;
    [Min(0.1f)] public float defaultWidth = 3f;
    public bool snapToGrid = true;

    // Mémoire du carve : cellules actuellement creusées + tile d'origine.
    [SerializeField, HideInInspector] List<CarvedCell> carved = new List<CarvedCell>();

    public int CarvedCount => carved.Count;

    float Step
    {
        get
        {
            if (indestructible == null) return 0.5f;
            Vector3 cs = indestructible.cellSize;
            return Mathf.Max(0.05f, Mathf.Min(cs.x, cs.y) * 0.5f); // moins d'une demi-cellule => pas de trous
        }
    }

    // ---------------------------------------------------------------- Courbe

    int Idx(int i, int n) => closed ? ((i % n) + n) % n : Mathf.Clamp(i, 0, n - 1);

    static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float t2 = t * t, t3 = t2 * t;
        return 0.5f * (2f * p1
                     + (-p0 + p2) * t
                     + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2
                     + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
    }

    /// <summary>Points denses de la courbe (espace local) avec leur largeur interpolée.</summary>
    public List<Sample> BuildSamples(float maxStep)
    {
        var result = new List<Sample>();
        int n = points.Count;
        if (n == 0) return result;
        if (n == 1)
        {
            result.Add(new Sample { localPos = points[0].position, width = points[0].width });
            return result;
        }

        float scale = Mathf.Max(0.0001f, Mathf.Abs(transform.lossyScale.x));
        int segCount = closed ? n : n - 1;

        for (int s = 0; s < segCount; s++)
        {
            ControlPoint c0 = points[Idx(s - 1, n)];
            ControlPoint c1 = points[Idx(s, n)];
            ControlPoint c2 = points[Idx(s + 1, n)];
            ControlPoint c3 = points[Idx(s + 2, n)];

            float len = Vector3.Distance(c1.position, c2.position) * scale;
            int steps = Mathf.Max(minSubdivisions, Mathf.CeilToInt(len / Mathf.Max(maxStep, 0.01f)));

            for (int k = 0; k < steps; k++)
            {
                float t = k / (float)steps;
                result.Add(new Sample
                {
                    localPos = CatmullRom(c0.position, c1.position, c2.position, c3.position, t),
                    width = Mathf.Lerp(c1.width, c2.width, t)
                });
            }
        }

        if (!closed)
        {
            var last = points[n - 1];
            result.Add(new Sample { localPos = last.position, width = last.width });
        }
        return result;
    }

    /// <summary>Met à jour le LineRenderer à partir des points de contrôle.</summary>
    public void UpdateLine()
    {
        var lr = GetComponent<LineRenderer>();
        if (lr == null) return;

        lr.useWorldSpace = false;
        lr.loop = closed;
        lr.widthMultiplier = 1f;

        var samples = BuildSamples(Step);
        if (samples.Count < 2)
        {
            lr.positionCount = 0;
            return;
        }

        int count = samples.Count;
        var positions = new Vector3[count];
        var dist = new float[count];
        for (int i = 0; i < count; i++)
        {
            positions[i] = samples[i].localPos;
            if (i > 0) dist[i] = dist[i - 1] + Vector3.Distance(positions[i], positions[i - 1]);
        }
        float total = Mathf.Max(dist[count - 1], 0.0001f);

        // widthCurve est normalisée sur la longueur de la ligne : on la reconstruit depuis nos largeurs.
        float scale = Mathf.Abs(transform.lossyScale.x);
        var keys = new Keyframe[count];
        for (int i = 0; i < count; i++)
        {
            float t = dist[i] / total;
            keys[i] = new Keyframe(t, samples[i].width);
        }
        var curve = new AnimationCurve(keys);
        for (int i = 0; i < count; i++) curve.SmoothTangents(i, 0f);

        lr.positionCount = count;
        lr.SetPositions(positions);
        lr.widthCurve = curve;
    }

    // ---------------------------------------------------------------- Carve

    HashSet<Vector3Int> ComputeWantedCells()
    {
        var wanted = new HashSet<Vector3Int>();
        float scale = Mathf.Abs(transform.lossyScale.x);

        foreach (var s in BuildSamples(Step))
        {
            Vector3 w = transform.TransformPoint(s.localPos);
            float r = s.width * 0.5f * scale;

            Vector3Int a = indestructible.WorldToCell(w - new Vector3(r, r, 0));
            Vector3Int b = indestructible.WorldToCell(w + new Vector3(r, r, 0));
            int minX = Mathf.Min(a.x, b.x) - 1, maxX = Mathf.Max(a.x, b.x) + 1;
            int minY = Mathf.Min(a.y, b.y) - 1, maxY = Mathf.Max(a.y, b.y) + 1;

            // La cellule qui contient le point est toujours creusée (même si la largeur < 1 cellule).
            Vector3Int c = indestructible.WorldToCell(w);
            wanted.Add(new Vector3Int(c.x, c.y, 0));

            for (int x = minX; x <= maxX; x++)
                for (int y = minY; y <= maxY; y++)
                {
                    var cell = new Vector3Int(x, y, 0);
                    Vector3 center = indestructible.GetCellCenterWorld(cell);
                    if (Vector2.Distance(center, w) <= r) wanted.Add(cell);
                }
        }
        return wanted;
    }

    /// <summary>
    /// Recalcule le chemin : rebouche les tiles qui ne sont plus sous la courbe,
    /// creuse les nouvelles. Appelable depuis le bouton de l'inspector.
    /// </summary>
    public void Carve()
    {
        if (indestructible == null)
        {
            Debug.LogWarning("LevelPathCarver : aucun tilemap 'indestructible' assigné.", this);
            return;
        }

#if UNITY_EDITOR
        UnityEditor.Undo.RegisterCompleteObjectUndo(new UnityEngine.Object[] { this, indestructible }, "Carve path");
#endif

        HashSet<Vector3Int> wanted = ComputeWantedCells();

        var kept = new List<CarvedCell>(carved.Count);
        var restoreCells = new List<Vector3Int>();
        var restoreTiles = new List<TileBase>();

        // 1) Cellules déjà creusées : on garde celles toujours sous la courbe, on rebouche les autres.
        foreach (var c in carved)
        {
            if (wanted.Remove(c.cell)) kept.Add(c);
            else { restoreCells.Add(c.cell); restoreTiles.Add(c.tile); }
        }

        // 2) Cellules restantes dans "wanted" = nouvelles zones à creuser.
        var clearCells = new List<Vector3Int>();
        foreach (var cell in wanted)
        {
            TileBase tile = indestructible.GetTile(cell);
            if (tile == null) continue; // rien à creuser
            kept.Add(new CarvedCell { cell = cell, tile = tile });
            clearCells.Add(cell);
        }

        if (restoreCells.Count > 0) indestructible.SetTiles(restoreCells.ToArray(), restoreTiles.ToArray());
        if (clearCells.Count > 0) indestructible.SetTiles(clearCells.ToArray(), new TileBase[clearCells.Count]);

        carved = kept;
        UpdateLine();
        MarkDirty();
    }

    /// <summary>Rebouche tout ce que ce chemin avait creusé.</summary>
    public void RestoreAll()
    {
        if (indestructible == null || carved.Count == 0) { carved.Clear(); return; }

#if UNITY_EDITOR
        UnityEditor.Undo.RegisterCompleteObjectUndo(new UnityEngine.Object[] { this, indestructible }, "Restore path");
#endif

        var cells = new Vector3Int[carved.Count];
        var tiles = new TileBase[carved.Count];
        for (int i = 0; i < carved.Count; i++) { cells[i] = carved[i].cell; tiles[i] = carved[i].tile; }
        indestructible.SetTiles(cells, tiles);

        carved.Clear();
        MarkDirty();
    }

    void MarkDirty()
    {
#if UNITY_EDITOR
        if (Application.isPlaying) return;
        UnityEditor.EditorUtility.SetDirty(this);
        if (indestructible != null) UnityEditor.EditorUtility.SetDirty(indestructible);
#endif
    }

    // ---------------------------------------------------------------- Utilitaires (éditeur)

    public Vector3 SnapWorld(Vector3 world)
    {
        if (!snapToGrid || indestructible == null) return world;
        Vector3 c = indestructible.GetCellCenterWorld(indestructible.WorldToCell(world));
        return new Vector3(c.x, c.y, world.z);
    }

    void Reset()
    {
        var lr = GetComponent<LineRenderer>();
        lr.useWorldSpace = false;
        lr.positionCount = 0;
    }
}