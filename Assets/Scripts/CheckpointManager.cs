using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using Team3.Analytics;

/// <summary>
/// Runs one scene as a row of rooms. Every room ends in an ExitZone, and each one except the
/// last room's is a checkpoint. Reaching a checkpoint starts the next room like a new level:
/// the player becomes a fresh cube at that room's spawn and cuts refill. Leftover pieces stay
/// where they are, frozen, as a trail through the corridor. R or falling reloads the scene in the
/// room the player has reached.
/// </summary>
public class CheckpointManager : MonoBehaviour
{
    [System.Serializable]
    public class Room
    {
        [Tooltip("Shown as the level title while the player is in this room.")]
        public string title;
        [Tooltip("Shown as the tip text while the player is in this room.")]
        [TextArea(2, 6)]
        public string tips;
        [Min(0)]
        public int cuts = 2;
        [Tooltip("Where the player starts this room, as a fresh cube.")]
        public Transform spawn;
        [Tooltip("Parent of this room's objects. The 2D side views only draw the current room.")]
        public Transform root;
        [Tooltip("The exit at the end of this room. A checkpoint, unless this is the last room.")]
        public ExitZone exit;
        [Tooltip("When the player reaches this room through a checkpoint, the camera switches to the 2D front view.")]
        public bool startIn2D;
        [Tooltip("Only counts this room's exit when the player touches it, not when they get past it. Turn on when the path runs beside or beyond the exit before reaching it (Difficult Level's pink door).")]
        public bool touchOnly;
    }

    public Room[] rooms;

    public LevelManager levelManager;
    public CutController cutController;
    public PieceControlManager colorManager;
    public HUD hud;
    public CameraRig camScript;
    public TMP_Text titleText;
    public TMP_Text tipText;

    public string checkpointMessage = "Checkpoint! You're whole again. Cuts refilled.";
    [Tooltip("The 2D side views look down the corridor, which lines every room up behind each other. When on, those views only draw the current room.")]
    public bool hideOtherRoomsInSideView = true;

    [Tooltip("Editor only: the room to start in when you press Play in this scene (0 = the first room).")]
    public int testStartRoom;

    [Tooltip("Seconds the player takes to grow back into a whole cube where it touched the checkpoint. 0 = instant. (R restarts still start at the Spawn.)")]
    [Min(0f)]
    public float reformTime = 0.45f;

    public int CurrentRoom { get; private set; }

    /// <summary>Cuts used in the rooms before the current one, so the clear screen can count the whole run.</summary>
    public int EarlierCutsUsed { get; private set; }
    /// <summary>Cuts handed out in the rooms before the current one (each room's Cuts).</summary>
    public int EarlierCutsGiven { get; private set; }

    // Carries the earlier rooms' cuts across an R / fall restart, which reloads the scene.
    static string carryScene;
    static int carryRoom = -1;
    static int carryUsed;
    static int carryGiven;

    private Renderer[][] roomRenderers;
    private bool finished;
    private int drawnRoom = -2;
    private Coroutine reform;

    void Awake()
    {
        if (levelManager == null) levelManager = FindFirstObjectByType<LevelManager>();
        if (cutController == null) cutController = FindFirstObjectByType<CutController>();
        if (colorManager == null) colorManager = FindFirstObjectByType<PieceControlManager>();
        if (hud == null) hud = FindFirstObjectByType<HUD>();
        if (camScript == null) camScript = FindFirstObjectByType<CameraRig>();

        if (!RoomsAreSetUp())
        {
            enabled = false;
            return;
        }
        levelManager.checkpoints = this;

        roomRenderers = new Renderer[rooms.Length][];
        for (int i = 0; i < rooms.Length; i++)
        {
            roomRenderers[i] = rooms[i].root != null
                ? rooms[i].root.GetComponentsInChildren<Renderer>(true)
                : new Renderer[0];
        }

        int start = LevelCatalog.TakeStartCheckpoint(SceneManager.GetActiveScene().name);
#if UNITY_EDITOR
        if (start < 0)
        {
            start = testStartRoom;
        }
#endif
        CurrentRoom = Mathf.Clamp(start, 0, rooms.Length - 1);
        if (carryScene == SceneManager.GetActiveScene().name && carryRoom == CurrentRoom)
        {
            EarlierCutsUsed = carryUsed;
            EarlierCutsGiven = carryGiven;
        }
        carryScene = null;

        // Awake runs before the camera's Start, so the camera starts on the player.
        Vector3 spawn = rooms[CurrentRoom].spawn.position;
        cutController.player.transform.position = spawn;
        cutController.player.GetComponent<Rigidbody>().position = spawn;
        ApplyRoom();
    }

    bool RoomsAreSetUp()
    {
        if (rooms == null || rooms.Length == 0)
        {
            Debug.LogError("CheckpointManager has no rooms.", this);
            return false;
        }
        for (int i = 0; i < rooms.Length; i++)
        {
            if (rooms[i].spawn == null || rooms[i].exit == null)
            {
                Debug.LogError("CheckpointManager: room " + (i + 1) + " needs a Spawn and an Exit.", this);
                return false;
            }
        }
        return true;
    }

    void Start()
    {
        // Start runs after scene loading and every Awake, including LevelManager's cut reset.
        ApplyRoom();
        EnterAnalyticsSegment();
    }

    // Analytics uses the menu's names: level "tutorial", segment = room + 1, segment name = lesson title.
    void EnterAnalyticsSegment()
    {
        var info = LevelCatalog.AnalyticsSegment(SceneManager.GetActiveScene().name, CurrentRoom, rooms.Length);
        CutAnalytics.BeginSegment(info, levelManager.cutsLeft, levelManager.maxCuts);
    }

    /// <summary>Called by an ExitZone when the player touches it.</summary>
    public void Reach(ExitZone exit)
    {
        if (finished) return;

        int index = System.Array.FindIndex(rooms, room => room.exit == exit);
        if (index < 0)
        {
            levelManager.CompleteLevel();
            return;
        }
        if (index < CurrentRoom)
        {
            return;
        }

        // The pennants of this exit and of any exits the player skipped turn green; only this one celebrates.
        for (int i = CurrentRoom; i <= index; i++)
        {
            rooms[i].exit.MarkReached(i == index);
        }

        // Capture the old room's time and remaining cuts BEFORE the checkpoint refills them:
        // checkpoint_reached, or level_complete at the last room's exit.
        // Skipped rooms are not assigned fabricated start/checkpoint events.
        CutAnalytics.CompleteSegment(index == rooms.Length - 1, levelManager.cutsLeft, levelManager.maxCuts);

        string scene = SceneManager.GetActiveScene().name;
        for (int i = CurrentRoom; i < index; i++)
        {
            MarkRoomDone(scene, i);
        }
        CurrentRoom = index;

        if (index == rooms.Length - 1)
        {
            finished = true;
            levelManager.CompleteLevel();
            return;
        }

        MarkRoomDone(scene, index);
        // Count this room's cuts before the next room refills them.
        EarlierCutsUsed += levelManager.CutsUsed();
        EarlierCutsGiven += levelManager.maxCuts;
        CurrentRoom = index + 1;
        RetireLeftovers(index);
        // Grow back in place (no jump to the Spawn, so the camera doesn't move).
        Bounds from = cutController.player.GetWorldShape().GetBounds();
        Vector3 growAt = FindGrowSpot(from, rooms[CurrentRoom].spawn.position);
        ResetPlayer(growAt);
        if (reformTime > 0f)
        {
            if (reform != null) StopCoroutine(reform);
            reform = StartCoroutine(Reform(from, growAt));
        }
        if (rooms[CurrentRoom].startIn2D && camScript != null)
        {
            camScript.SetFrontView2D();
        }
        ApplyRoom();
        EnterAnalyticsSegment();
        levelManager.ShowMessage(checkpointMessage);
    }

    // A checkpoint inside a one-lesson level (Difficult Level) doesn't complete it; only its last room does.
    void MarkRoomDone(string scene, int room)
    {
        if (LevelCatalog.EndsLesson(scene, room, rooms.Length)) LevelCatalog.MarkComplete(scene, room);
    }

    /// <summary>Makes the next load of this scene start in the current room. LevelManager calls it before restarting.</summary>
    public void RememberForRestart()
    {
        LevelCatalog.SetStartCheckpoint(SceneManager.GetActiveScene().name, CurrentRoom);
        carryScene = SceneManager.GetActiveScene().name;
        carryRoom = CurrentRoom;
        carryUsed = EarlierCutsUsed;
        carryGiven = EarlierCutsGiven;
    }

    void ApplyRoom()
    {
        Room room = rooms[CurrentRoom];
        levelManager.maxCuts = room.cuts;
        levelManager.cutsLeft = room.cuts;

        if (titleText != null) titleText.text = room.title;
        if (tipText != null) tipText.text = room.tips;
        if (hud != null) hud.ResetRestartTip();

        for (int i = 0; i < rooms.Length; i++)
        {
            rooms[i].exit.showLabel = i == CurrentRoom;
        }
        drawnRoom = -2;
    }

    void ResetPlayer(Vector3 position)
    {
        CuttablePiece player = cutController.player;
        player.SetWorldShape(ConvexShape.MakeBox(player.boxSize).MoveBy(position));

        Rigidbody rb = player.GetComponent<Rigidbody>();
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        PieceColor color = player.GetComponent<PieceColor>();
        if (color != null && colorManager != null)
        {
            color.SetColor(PieceColor.PieceColorType.Blue, colorManager.blueMaterial, colorManager.orangeMaterial);
        }
    }

    // Where a whole cube fits closest to where the player touched the checkpoint: standing on the same spot,
    // or slid along the way to the Spawn (which is always clear) if a wall or a leftover is in the way.
    Vector3 FindGrowSpot(Bounds piece, Vector3 spawn)
    {
        CuttablePiece player = cutController.player;
        Rigidbody body = player.GetComponent<Rigidbody>();
        Vector3 half = player.boxSize * 0.5f;
        Vector3 here = new Vector3(piece.center.x, piece.min.y + half.y, piece.center.z);
        const int steps = 24;
        for (int i = 0; i <= steps; i++)
        {
            Vector3 center = Vector3.Lerp(here, spawn, i / (float)steps);
            bool blocked = false;
            foreach (Collider hit in Physics.OverlapBox(center, half * 0.98f, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.attachedRigidbody != body)
                {
                    blocked = true;
                    break;
                }
            }
            if (!blocked) return center;
        }
        return spawn;
    }

    // The checkpoint's "whole again" moment: instead of popping, the player swells from the cut piece's shape
    // into the full cube, feet staying on the floor, with a small overshoot. The real shape is already the full
    // cube (ResetPlayer); this only animates the transform, with physics and controls paused.
    IEnumerator Reform(Bounds from, Vector3 toPos)
    {
        CuttablePiece player = cutController.player;
        Transform t = player.transform;
        Rigidbody rb = player.GetComponent<Rigidbody>();
        PlayerController move = player.GetComponent<PlayerController>();
        bool moveWas = move != null && move.enabled;
        bool cutWas = cutController.enabled;
        bool colorWas = colorManager != null && colorManager.enabled;
        RigidbodyInterpolation interpolation = rb.interpolation;

        Vector3 full = player.boxSize;
        Vector3 startScale = new Vector3(
            Mathf.Max(0.05f, from.size.x / full.x),
            Mathf.Max(0.05f, from.size.y / full.y),
            Mathf.Max(0.05f, from.size.z / full.z));
        Vector3 fromFeet = new Vector3(from.center.x, from.min.y, from.center.z);
        Vector3 toFeet = toPos - Vector3.up * (full.y * 0.5f);

        rb.isKinematic = true;
        rb.interpolation = RigidbodyInterpolation.None;
        if (move != null) move.enabled = false;
        cutController.enabled = false;
        if (colorManager != null) colorManager.enabled = false;

        float timer = 0f;
        while (timer < reformTime)
        {
            timer += Time.deltaTime;
            float k = Mathf.Clamp01(timer / reformTime);
            Vector3 scale = Vector3.LerpUnclamped(startScale, Vector3.one, EaseOutBack(k));
            Vector3 feet = Vector3.Lerp(fromFeet, toFeet, Mathf.SmoothStep(0f, 1f, k));
            Vector3 pos = feet + Vector3.up * (full.y * Mathf.Max(0.05f, scale.y) * 0.5f);
            t.position = pos;
            rb.position = pos;
            t.localScale = scale;
            yield return null;
        }

        t.localScale = Vector3.one;
        t.position = toPos;
        rb.position = toPos;
        Physics.SyncTransforms();
        rb.isKinematic = false;
        rb.interpolation = interpolation;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        if (move != null) move.enabled = moveWas;
        cutController.enabled = cutWas;
        if (colorManager != null) colorManager.enabled = colorWas;
        reform = null;
    }

    // 0 -> 1 with a ~10% overshoot near the end, like paper springing back into shape.
    static float EaseOutBack(float k)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        float m = k - 1f;
        return 1f + c3 * m * m * m + c1 * m * m;
    }

    // Leftovers stay where they are as a trail through the corridor. They are frozen and parented to the
    // room they were left in (so the side views still hide them), and F can't switch back to them.
    void RetireLeftovers(int room)
    {
        cutController.ForgetLeftover();
        Transform root = rooms[room].root;
        foreach (CuttablePiece piece in FindObjectsByType<CuttablePiece>(FindObjectsSortMode.None))
        {
            // Skip the player and pieces already left behind in an earlier room.
            if (piece == cutController.player || piece.transform.parent != null) continue;

            PieceCarry carry = piece.GetComponent<PieceCarry>();
            if (carry != null) Destroy(carry);
            Rigidbody rb = piece.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.constraints = RigidbodyConstraints.FreezeAll;
            }
            if (root != null) piece.transform.SetParent(root, true);
        }
        if (root != null) roomRenderers[room] = root.GetComponentsInChildren<Renderer>(true);
        drawnRoom = -2;
    }

    void FixedUpdate()
    {
        // Also counts a checkpoint the player got past without touching it,
        // by jumping over it or walking around it in 3D.
        if (finished) return;

        Room room = rooms[CurrentRoom];
        if (room.touchOnly) return;
        Vector3 fromExit = cutController.player.transform.position - room.exit.transform.position;
        fromExit.y = 0f;
        if (Vector3.Dot(fromExit, Ahead(room)) > 0f)
        {
            Reach(room.exit);
        }
    }

    void LateUpdate()
    {
        int drawOnly = -1;
        if (hideOtherRoomsInSideView && camScript != null && camScript.is2D)
        {
            Vector3 ahead = Ahead(rooms[CurrentRoom]);
            if (ahead.sqrMagnitude > 0.0001f && Mathf.Abs(Vector3.Dot(camScript.GetCamForward(), ahead.normalized)) > 0.7071f)
            {
                drawOnly = CurrentRoom;
            }
        }
        if (drawOnly == drawnRoom) return;
        drawnRoom = drawOnly;

        for (int i = 0; i < roomRenderers.Length; i++)
        {
            bool hide = drawOnly >= 0 && i != drawOnly;
            foreach (Renderer rend in roomRenderers[i])
            {
                if (rend != null) rend.forceRenderingOff = hide;
            }
        }
    }

    // The flat direction from a room's spawn to its exit.
    static Vector3 Ahead(Room room)
    {
        Vector3 ahead = room.exit.transform.position - room.spawn.position;
        ahead.y = 0f;
        return ahead;
    }

    void OnDrawGizmos()
    {
        if (rooms == null) return;

        Vector3 size = new Vector3(2f, 2f, 2f);
        if (cutController != null && cutController.player != null)
        {
            size = cutController.player.boxSize;
        }

        Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.9f);
        foreach (Room room in rooms)
        {
            if (room == null || room.spawn == null) continue;
            Gizmos.DrawWireCube(room.spawn.position, size);
            if (room.exit != null)
            {
                Gizmos.DrawLine(room.spawn.position, room.exit.transform.position);
            }
        }
    }
}
