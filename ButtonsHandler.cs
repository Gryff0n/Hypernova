using UnityEngine;
using UnityEngine.SceneManagement;

public class ButtonsHandler : MonoBehaviour
{
    public void PlayButton()
    {
        // if level 0 is completed, load levelsSelection scene, if not, load level0 scene.
        SceneLoader.Load("LevelsSelection");
    }

    public void LevelSelection()
    {
        SceneLoader.Load("LevelsSelection");
    }

    public void LoadLevel(int levelIndex) // level 0 = levelIndex 0
    {
        SceneLoader.Load(levelIndex + 3);
    }

    public void ReloadLevel()
    {
        int currentSceneIndex = SceneManager.GetActiveScene().buildIndex;
        SceneLoader.Reload(true);
    }

    public void ResetButton()
    {
        PlayerData.Instance.ResetAll();
    }

    public void LoadNextLevel()
    {
        int currentSceneIndex = SceneManager.GetActiveScene().buildIndex;
        SceneLoader.Load(currentSceneIndex + 1);
    }

    public void LoadMainMenu()
    {
        SceneLoader.Load("Menu");
    }
}