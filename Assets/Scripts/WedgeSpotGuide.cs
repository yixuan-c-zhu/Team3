using UnityEngine;

// The same spot guide AimZone draws when Show Spot Guide is on (it frames the player standing on the
// spot, follows them around the spot, and falls back to the slice left there or to the spot itself),
// but drawn as a wedge (a ramp) instead of a box. Seen from the side the wedge is an isosceles right
// triangle sized to the player: both legs are the player's width or height, whichever is smaller, so it
// always fits inside their body and grows or shrinks with them. Its tall edge sits on the player's High Side face.
// Use: turn off Show Spot Guide on the AimZone, put this on its own object, and give it a LineRenderer
// on another object to draw with (this script switches that object on and off).
public class WedgeSpotGuide : MonoBehaviour
{
    [Tooltip("The AimZone whose spot this guide sits on. Turn off its Show Spot Guide.")]
    public AimZone aimZone;
    [Tooltip("The dashed line to draw the wedge with. Keep it on a different object from this script.")]
    public LineRenderer line;
    [Tooltip("World direction the wedge rises toward. (1, 0, 0) means its tall side faces +X.")]
    public Vector3 highSide = Vector3.right;

    // Same numbers as AimZone's own guide.
    const float guideMargin = 0.04f;
    const float guideLift = 0.02f;

    private CutController cutController;

    void Awake()
    {
        cutController = FindFirstObjectByType<CutController>();
        if (line == null)
        {
            return;
        }
        line.useWorldSpace = true;
        line.loop = false;

        // Like AimZone's guide: hidden in 2D unless it overlaps the player in depth.
        Fadeable fade = line.GetComponent<Fadeable>();
        if (fade == null)
        {
            fade = line.gameObject.AddComponent<Fadeable>();
        }
        fade.hideIn2D = true;
    }

    void Update()
    {
        if (aimZone == null || line == null || aimZone.pieceSpot == null)
        {
            return;
        }
        if (cutController == null || cutController.player == null || cutController.state != CutController.State.Normal)
        {
            return;
        }

        bool canStart = !aimZone.IsBusy && !aimZone.IsBuilt;
        line.gameObject.SetActive(canStart);
        if (!canStart)
        {
            return;
        }

        PieceSpot spot = aimZone.pieceSpot;
        float floor = spot.GetFloorCenter().y;
        Bounds playerBounds = cutController.player.GetComponent<Collider>().bounds;
        CuttablePiece spotPiece = spot.GetPiece();
        // What the wedge frames: the player on the spot, else the slice left there, else a player-sized
        // box standing on the spot (a preview of the cut they can make there).
        Bounds footprint;
        if (spot.Holds(playerBounds))
        {
            footprint = playerBounds;
        }
        else if (spotPiece != null)
        {
            footprint = spotPiece.GetComponent<Collider>().bounds;
        }
        else
        {
            Vector3 center = spot.GetFloorCenter() + Vector3.up * (playerBounds.size.y / 2f);
            footprint = new Bounds(center, playerBounds.size);
        }
        SetWedgeLines(GetWedgeBox(footprint, floor));
    }

    // The box the wedge fills. Both legs of the triangle (the run along High Side and the rise) are the
    // footprint's width or height, whichever is smaller, so the wedge always fits on the body it frames.
    // The run ends at the footprint's High Side face; the depth is the footprint's full depth.
    Bounds GetWedgeBox(Bounds footprint, float floor)
    {
        int rise = GetRiseAxis();
        int across = rise == 0 ? 2 : 0;
        float leg = Mathf.Min(footprint.size[rise], footprint.max.y - floor);

        Vector3 min = footprint.min;
        Vector3 max = footprint.max;
        if (highSide[rise] >= 0f)
        {
            min[rise] = max[rise] - leg;
        }
        else
        {
            max[rise] = min[rise] + leg;
        }
        min.y = floor;
        max.y = floor + leg;

        // Same small margin as AimZone's guide on every side, kept equal on both legs.
        min[rise] = min[rise] - guideMargin;
        max[rise] = max[rise] + guideMargin;
        min[across] = min[across] - guideMargin;
        max[across] = max[across] + guideMargin;
        min.y = min.y + guideLift;
        max.y = max.y + guideLift + guideMargin * 2f;

        Bounds box = new Bounds();
        box.SetMinMax(min, max);
        return box;
    }

    int GetRiseAxis()
    {
        return Mathf.Abs(highSide.x) >= Mathf.Abs(highSide.z) ? 0 : 2;
    }

    // A wedge filling the box: flat on the bottom, full height on the high side, zero height on the low side.
    void SetWedgeLines(Bounds box)
    {
        int rise = GetRiseAxis();
        int across = rise == 0 ? 2 : 0;
        bool positive = highSide[rise] >= 0f;
        float low = positive ? box.min[rise] : box.max[rise];
        float high = positive ? box.max[rise] : box.min[rise];
        float near = box.min[across];
        float far = box.max[across];
        float bottom = box.min.y;
        float top = box.max.y;

        Vector3 b0 = Point(rise, across, low, near, bottom);
        Vector3 b1 = Point(rise, across, high, near, bottom);
        Vector3 b2 = Point(rise, across, high, far, bottom);
        Vector3 b3 = Point(rise, across, low, far, bottom);
        Vector3 t1 = Point(rise, across, high, near, top);
        Vector3 t2 = Point(rise, across, high, far, top);

        // One unbroken path over all 9 edges (two edges are drawn twice).
        Vector3[] path = { b0, b1, b2, b3, b0, t1, t2, b3, b2, t2, t1, b1 };
        line.positionCount = path.Length;
        line.SetPositions(path);
    }

    static Vector3 Point(int rise, int across, float riseValue, float acrossValue, float y)
    {
        Vector3 point = Vector3.zero;
        point[rise] = riseValue;
        point[across] = acrossValue;
        point.y = y;
        return point;
    }
}
