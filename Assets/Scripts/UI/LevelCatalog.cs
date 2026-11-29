using UnityEngine;
using UnityEngine.SceneManagement;
using Team3.Analytics;

/// <summary>Player-facing chapters are independent of legacy scene names/build indices.</summary>
public static class LevelCatalog
{
    public const string MenuScene = "MainMenu";
    public const string TutorialScene = "Tutorial";
    const string CompletionPrefix = "CrossSection.Completed.";

    public sealed class Lesson
    {
        public readonly string Scene, Title, Description, Mechanic;
        public readonly int Illustration;
        /// <summary>The checkpoint (room) the lesson starts at inside its scene. The tutorial lessons share one scene.</summary>
        public readonly int Checkpoint;
        /// <summary>Key for the completion save. The rooms keep their old IDs, so earlier progress still counts.</summary>
        public readonly string Id;
        public Lesson(string scene, string title, string description, string mechanic, int illustration)
            : this(scene, 0, scene, title, description, mechanic, illustration) { }
        public Lesson(string scene, int checkpoint, string id, string title, string description, string mechanic, int illustration)
        {
            Scene = scene; Checkpoint = checkpoint; Id = id;
            Title = title; Description = description;
            Mechanic = mechanic; Illustration = illustration;
        }
    }

    public sealed class Chapter
    {
        public readonly string Label, Title, Description, Tag, ColorClass;
        /// <summary>Level name written to analytics (tutorial / level01 / level02 / level03). Stays with the level, not its menu slot:
        /// the menu was reordered in Nov 2026 (LEVEL 01 = Difficult Level = level03), and old data keeps meaning the same level.</summary>
        public readonly string AnalyticsId;
        public readonly Lesson[] Lessons;
        public Chapter(string analyticsId, string label, string title, string description, string tag, string colorClass, params Lesson[] lessons)
        {
            AnalyticsId = analyticsId;
            Label = label; Title = title; Description = description;
            Tag = tag; ColorClass = colorClass; Lessons = lessons;
        }
    }

    public static readonly Chapter[] Chapters =
    {
        new Chapter("tutorial", "START HERE", "Tutorial", "A small cut. A whole new possibility.", "THE FUNDAMENTALS", "tutorial",
            new Lesson(TutorialScene, 0, "Level1", "Cut to fit", "A low ceiling, a wall that hides a gap, and a road that ends. Change your shape and your view to get through.", "CUTTING + PERSPECTIVE", 0),
            new Lesson(TutorialScene, 1, "FirstBridge", "First bridge", "Leave a thin slice on the gold ledge and line it up with the gap. Your bridge is made of your color.", "AIM + COLOR", 6),
            new Lesson(TutorialScene, 2, "BuildingBridge", "Building Bridge", "The road ends in 2D. Find the hidden path, leave a slice of yourself on the ledge, and line it up with the gap from the lookout.", "HIDDEN PATHS + CUTTING + AIM", 6)),
        new Chapter("level03", "LEVEL 01", "Difficult Level", "Everything you've learned, all at once.", "CHALLENGE", "glass",
            new Lesson("DifficultLevel", "Difficult Level", "A harder puzzle that combines cutting, perspective and color.", "CUTTING + PERSPECTIVE + COLOR", 8)),
        new Chapter("level01", "LEVEL 02", "New Level", "Explore a new puzzle with color and perspective.", "COLOR + PERSPECTIVE", "jump",
            new Lesson("NewLevel", "New Level", "Use color switching and perspective to overcome obstacles and reach the exit.", "COLOR + PERSPECTIVE", 4)),
        new Chapter("level02", "LEVEL 03", "Glass Paradox", "Blue can't get in. Orange can't stand.", "PERSPECTIVE + COLOR", "glass",
            new Lesson("GlassParadox", "Glass Paradox", "Whatever you line up turns into glass of your slice's color. Pick the color, then find the one floor that holds you.", "AIM + COLOR + SWITCHING", 8))
    };

    public static bool IsComplete(string id) => PlayerPrefs.GetInt(CompletionPrefix + id, 0) == 1;
    public static int CompletedCount(Chapter chapter)
    {
        int count = 0;
        foreach (var lesson in chapter.Lessons) if (IsComplete(lesson.Id)) count++;
        return count;
    }
    public static void MarkComplete(string scene, int checkpoint = 0)
    {
        var lesson = LessonAt(scene, checkpoint);
        if (lesson == null) return;
        PlayerPrefs.SetInt(CompletionPrefix + lesson.Id, 1);
        PlayerPrefs.Save();
    }
    public static Lesson Find(string scene, int checkpoint = 0)
    {
        foreach (var chapter in Chapters)
            foreach (var lesson in chapter.Lessons)
                if (lesson.Scene == scene && lesson.Checkpoint == checkpoint) return lesson;
        return null;
    }
    /// <summary>
    /// The lesson a room (checkpoint, 0-based) belongs to: the scene's last lesson that starts at or before it.
    /// A one-lesson level with checkpoints (Difficult Level) has every room in its single lesson.
    /// </summary>
    public static Lesson LessonAt(string scene, int checkpoint)
    {
        Lesson best = null;
        foreach (var chapter in Chapters)
            foreach (var lesson in chapter.Lessons)
                if (lesson.Scene == scene && lesson.Checkpoint <= checkpoint && (best == null || lesson.Checkpoint > best.Checkpoint))
                    best = lesson;
        return best;
    }
    /// <summary>True when finishing this room finishes its lesson: it is the scene's last room, or the next room starts a new lesson.</summary>
    public static bool EndsLesson(string scene, int checkpoint, int roomCount)
    {
        return checkpoint >= roomCount - 1 || Find(scene, checkpoint + 1) != null;
    }
    /// <summary>
    /// Analytics names for a checkpoint (0-based) of a scene: menu level ID/title and the lesson title the player sees.
    /// Lesson.Id stays the save key and is not written to analytics. Scenes outside the catalog fall back to the scene name.
    /// </summary>
    public static SegmentInfo AnalyticsSegment(string scene, int checkpoint, int segmentCount)
    {
        var found = LessonAt(scene, checkpoint);
        if (found != null)
            foreach (var chapter in Chapters)
                foreach (var lesson in chapter.Lessons)
                    if (lesson == found)
                        return new SegmentInfo(scene, chapter.AnalyticsId, chapter.Title, checkpoint + 1, segmentCount, lesson.Title);
        string fallback = string.IsNullOrEmpty(scene) ? "unknown" : scene;
        return new SegmentInfo(fallback, fallback.ToLowerInvariant(), fallback, checkpoint + 1, segmentCount, "segment_" + (checkpoint + 1));
    }

    // The tutorial and the last level end at chapter select; every other level leads into the next one.
    // Lessons that share a scene (the tutorial's rooms) move on after the last one.
    public static string NextScene(string scene)
    {
        for (int c = 0; c < Chapters.Length; c++)
        {
            var lessons = Chapters[c].Lessons;
            for (int i = lessons.Length - 1; i >= 0; i--)
            {
                if (lessons[i].Scene != scene) continue;
                if (i + 1 < lessons.Length) return lessons[i + 1].Scene;
                bool lastChapter = c + 1 >= Chapters.Length;
                return scene == TutorialScene || lastChapter ? MenuScene : Chapters[c + 1].Lessons[0].Scene;
            }
        }
        return MenuScene;
    }
    public static bool CanLoad(string scene) => Application.CanStreamedLevelBeLoaded(scene);
    public static void Load(string scene) => Load(scene, 0);
    /// <summary>Loads the lesson's scene, starting at the lesson's checkpoint.</summary>
    public static void Load(Lesson lesson) => Load(lesson.Scene, lesson.Checkpoint);
    public static void Load(string scene, int checkpoint)
    {
        if (!CanLoad(scene))
        {
            Debug.LogError("Scene is missing from the build scene list: " + scene);
            return;
        }
        SetStartCheckpoint(scene, checkpoint);
        // Starting the Tutorial (not restarting a room with R) hands the control cards out one by one again.
        if (scene == TutorialScene) TutorialHudLayout.ForgetLearned();
        HelpPanel.CloseAll();
        Time.timeScale = 1f;
        SceneManager.LoadScene(scene);
    }

    // The checkpoint the next load of a scene starts at. Load and restarts set it; the scene's CheckpointManager takes it.
    static string startScene;
    static int startCheckpoint;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ClearStartCheckpoint() => startScene = null;

    public static void SetStartCheckpoint(string scene, int checkpoint)
    {
        startScene = scene;
        startCheckpoint = checkpoint;
    }

    /// <summary>The checkpoint this scene was asked to start at, or -1 if none. Clears it.</summary>
    public static int TakeStartCheckpoint(string scene)
    {
        if (startScene != scene) return -1;
        startScene = null;
        return startCheckpoint;
    }
}
