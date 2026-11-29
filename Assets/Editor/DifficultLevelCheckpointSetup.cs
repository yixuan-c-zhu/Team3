using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click setup: splits Difficult Level into two rooms with a checkpoint right behind the second
/// pink door (DoorB). Room 1 = start to the door (5 cuts), room 2 = behind the door to the Exit (3 cuts).
/// Neither room switches to 2D. Both rooms are touch-only, because the path runs past both exits
/// along x before you reach them (plate 2 sits beyond DoorB; the ledge runs around the exit house).
/// Safe to run twice: it stops if the scene already has a CheckpointManager.
/// </summary>
public static class DifficultLevelCheckpointSetup
{
    const string ScenePath = "Assets/Scenes/DifficultLevel.unity";
    const int Room1Cuts = 5;
    const int Room2Cuts = 3;

    [MenuItem("Tools/Team3/Add Difficult Level checkpoint (behind pink door B)")]
    public static void Run()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogError("Stop Play mode first: changes made in Play mode don't save.");
            return;
        }

        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            scene = EditorSceneManager.OpenScene(ScenePath);
        }

        var systems = GameObject.Find("GameSystems");
        var exitGo = GameObject.Find("Exit");
        var door = GameObject.Find("DoorB");
        var player = GameObject.Find("Player");
        if (systems == null || exitGo == null || door == null || player == null)
        {
            Debug.LogError("Difficult Level checkpoint: couldn't find GameSystems, Exit, DoorB or Player.");
            return;
        }
        if (systems.GetComponent<CheckpointManager>() != null)
        {
            Debug.LogWarning("Difficult Level already has a CheckpointManager; nothing changed.");
            Selection.activeGameObject = systems;
            return;
        }

        var level = systems.GetComponent<LevelManager>();
        var exit = exitGo.GetComponent<ExitZone>();

        // DoorB is a 1.3-wide gap in the thin wall along the path (wall at z ~0.1..0.5).
        // "Behind" is the back side, z > wall. The back floor (GroundLegde3) top is at y = 0.
        Bounds d = door.GetComponent<Collider>().bounds;
        float floorY = Mathf.Round(d.min.y);
        float cx = d.center.x;

        // Spawn 1: where the player starts today.
        var spawn1 = new GameObject("Spawn 1");
        Undo.RegisterCreatedObjectUndo(spawn1, "Add checkpoint");
        spawn1.transform.position = player.transform.position;

        // Checkpoint trigger: a 2 x 3 x 2 box right behind the door gap.
        var checkpoint = Object.Instantiate(exitGo, exitGo.transform.parent);
        Undo.RegisterCreatedObjectUndo(checkpoint, "Add checkpoint");
        checkpoint.name = "Checkpoint 1";
        checkpoint.transform.SetPositionAndRotation(new Vector3(cx, floorY + 1.5f, d.max.z + 1.05f), Quaternion.identity);
        checkpoint.transform.localScale = new Vector3(2f, 3f, 2f);
        var checkpointZone = checkpoint.GetComponent<ExitZone>();
        checkpointZone.levelManager = level;

        // Spawn 2: a fresh 2x2x2 cube just behind the checkpoint, clear of the thin wall.
        var spawn2 = new GameObject("Spawn 2");
        Undo.RegisterCreatedObjectUndo(spawn2, "Add checkpoint");
        spawn2.transform.position = new Vector3(cx, floorY + 1f, d.max.z + 2.1f);

        // Floating CHECKPOINT label (paper-style scenes show a pennant instead).
        if (exit.exitText != null)
        {
            var label = Object.Instantiate(exit.exitText.gameObject, exit.exitText.transform.parent);
            Undo.RegisterCreatedObjectUndo(label, "Add checkpoint");
            label.name = "CheckpointText 1";
            var tmp = label.GetComponent<TMP_Text>();
            tmp.text = "CHECKPOINT";
            checkpointZone.exitText = tmp;
        }

        var manager = Undo.AddComponent<CheckpointManager>(systems);
        manager.levelManager = level;
        manager.hideOtherRoomsInSideView = false;
        manager.checkpointMessage = "Checkpoint! You're whole again. Cuts refilled. <color=#FFD54A>R</color> restarts from here.";
        manager.rooms = new[]
        {
            new CheckpointManager.Room
            {
                title = "", tips = "", cuts = Room1Cuts,
                spawn = spawn1.transform, exit = checkpointZone,
                startIn2D = false, touchOnly = true,
            },
            new CheckpointManager.Room
            {
                title = "", tips = "", cuts = Room2Cuts,
                spawn = spawn2.transform, exit = exit,
                startIn2D = false, touchOnly = true,
            },
        };

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = checkpoint;
        Debug.Log("Difficult Level: checkpoint added behind DoorB at " + checkpoint.transform.position + ", spawn 2 at " + spawn2.transform.position + ". Scene saved.");
    }
}
