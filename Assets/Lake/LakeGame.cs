using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public sealed partial class LakeGame : MonoBehaviour
{
    enum State { Ready, Sailing, Paused, Won, Lost, TimedOut }
    enum Route { MorningEasy, MorningHard, NightEasy, NightHard }

    [System.Serializable]
    sealed class Treasure
    {
        public Transform Model, Marker;
        public Light NightLight;
        public Vector2 Position;
        public int Kind;
        public bool Collected;
    }

    [System.Serializable]
    sealed class Hazard
    {
        public Transform Model;
        public Vector2 Origin, Position, PreviousPosition;
        public float Radius;
        public bool Drifts, HardOnly;
    }

    [System.Serializable]
    struct Ripple
    {
        public Transform Model;
        public float Phase;
    }

    static readonly string[] Goods = { "紅玉紅茶", "魚池香菇", "魚池咖啡" };
    static readonly string[] RouteNames = { "早上・簡單", "早上・困難", "晚上・簡單", "晚上・困難" };
    static readonly Vector2 Harbor = new(0, -69);
    static readonly Vector2[] LongRoute =
    {
        new(-22,-66), new(-43,-57), new(-59,-35), new(-68,-10), new(-55,22),
        new(-54,51), new(-38,74), new(-7,84), new(24,87)
    };
    static readonly Vector2[] ShortRoute =
    {
        new(0,-52), new(-5,-43), new(1,-31), new(-5,-19), new(0,-7),
        new(10,0), new(15,12), new(11,26), new(3,40)
    };
    static readonly Color Gold = new(1f, .79f, .31f);
    static readonly Color Ink = new(.025f, .15f, .18f, .94f);
    static readonly Color Cream = new(.98f, .98f, .88f);
    static readonly Vector2 Bounds = new(88f, 100f);
    static readonly (float offset, float radius)[] BoatFootprint =
        { (-1.05f, 1.62f), (.7f, 1.69f), (2.43f, 1.34f), (3.72f, .66f) };
    const float TreasureRadius = 1.07f;
    const float PickupRange = 2f;
    const float TimeLimit = 180f;

    // Play Mode script reloads must retain the data that matches the generated scene.
    [SerializeField] List<Treasure> treasures = new();
    [SerializeField] List<Hazard> hazards = new();
    [SerializeField] List<Ripple> ripples = new();
    [SerializeField] int[] haul = new int[3];
    readonly Dictionary<Color, Material> palette = new();
    readonly System.Random random = new(481);

    [SerializeField] Transform scenery, boat, helm;
    [SerializeField] Camera view;
    [SerializeField] Light sun;
    [SerializeField] Renderer lakeSurface;
    [SerializeField] Material treasureBeacon;
    [SerializeField] Font font;
    [SerializeField] State state;
    [SerializeField] Route selectedRoute;
    [SerializeField] Vector2 position;
    [SerializeField] float heading, speed, elapsed, clock, noticeTime;
    [SerializeField] int collected;
    [SerializeField] string notice;
    [SerializeField] Color noticeColor;
    [System.NonSerialized] Treasure nearbyTreasure;
    [System.NonSerialized] GUIStyle textStyle, buttonStyle;
    Texture2D white;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Launch()
    {
        if (SceneManager.GetActiveScene().name == "SampleScene")
            new GameObject("日月潭・湖上尋寶").AddComponent<LakeGame>();
    }

    void Awake() => InitializeLake();

    void OnEnable()
    {
        if (!Application.isPlaying || (boat && sun && lakeSurface && treasureBeacon &&
            treasures.Count > 0 && hazards.Exists(hazard => hazard.HardOnly))) return;

        // A scene started with an older script may already have lost its runtime lists.
        foreach (Transform child in transform)
        {
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }
        treasures.Clear();
        hazards.Clear();
        ripples.Clear();
        if (haul == null || haul.Length != Goods.Length) haul = new int[Goods.Length];
        InitializeLake();
    }

    void InitializeLake()
    {
        foreach (var camera in FindObjectsByType<Camera>())
            camera.gameObject.SetActive(false);
        foreach (var light in FindObjectsByType<Light>())
            light.enabled = false;
        foreach (var volume in FindObjectsByType<UnityEngine.Rendering.Volume>())
            volume.enabled = false;

        QualitySettings.antiAliasing = 4;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = Hex(0xA2DDE4);
        RenderSettings.fogDensity = .006f;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = Hex(0xB7D5DD);

        sun = new GameObject("湖面主光").AddComponent<Light>();
        sun.transform.SetParent(transform);
        sun.type = LightType.Directional;
        sun.color = Hex(0xFFF1CC);
        sun.intensity = 1.45f;
        sun.transform.rotation = Quaternion.Euler(42, -40, 0);

        font = Font.CreateDynamicFontFromOSFont(
            new[] { "Microsoft JhengHei", "PingFang TC", "Noto Sans CJK TC" }, 28);
        scenery = Group("湖景", transform, Vector3.zero);
        lakeSurface = BuildLake();
        BuildBoat();

        view = new GameObject("駕駛視角").AddComponent<Camera>();
        view.gameObject.AddComponent<AudioListener>();
        view.transform.SetParent(boat, false);
        view.transform.localPosition = new Vector3(0, 2.05f, -.95f);
        view.transform.localRotation = Quaternion.Euler(7, 0, 0);
        view.fieldOfView = 69;
        view.nearClipPlane = .06f;
        view.farClipPlane = 440f;
        view.clearFlags = CameraClearFlags.SolidColor;
        view.backgroundColor = Hex(0x88DAEE);
        lakeSurface.gameObject.AddComponent<LakeReflection>().Configure(view, lakeSurface);
        ResetRound(State.Ready);
        Pose();
    }

    void ResetRound(State next)
    {
        state = next;
        position = Harbor;
        heading = speed = elapsed = clock = noticeTime = 0;
        collected = 0;
        nearbyTreasure = null;
        System.Array.Clear(haul, 0, haul.Length);
        bool hardRoute = ((int)selectedRoute & 1) != 0;
        Vector2[] course = hardRoute ? ShortRoute : LongRoute;
        foreach (var hazard in hazards)
            if (hazard.HardOnly) hazard.Model.gameObject.SetActive(hardRoute);
        for (int i = 0; i < treasures.Count; i++)
        {
            var item = treasures[i];
            item.Position = course[i];
            item.Marker.position = At(item.Position, .06f);
            item.Collected = false;
            item.Model.gameObject.SetActive(true);
            item.Marker.gameObject.SetActive(true);
        }
        ApplyTimeOfDay();
        AnimateLake();
        foreach (var hazard in hazards) hazard.PreviousPosition = hazard.Position;
        Pose();
    }

    void StartRoute(Route route)
    {
        selectedRoute = route;
        ResetRound(State.Sailing);
    }

    void ApplyTimeOfDay()
    {
        bool night = (int)selectedRoute >= (int)Route.NightEasy;
        sun.color = Hex(night ? 0xA0BDF7 : 0xFFF1CC);
        sun.intensity = night ? .65f : 1.45f;
        sun.transform.rotation = Quaternion.Euler(night ? 32 : 42, -40, 0);
        view.backgroundColor = Hex(night ? 0x14253E : 0x88DAEE);
        RenderSettings.fogColor = Hex(night ? 0x233753 : 0xA2DDE4);
        RenderSettings.ambientLight = Hex(night ? 0x6B83A4 : 0xB7D5DD);
        lakeSurface.sharedMaterial.SetFloat("_Night", night ? 1 : 0);
        treasureBeacon.SetColor("_EmissionColor", night ? Hex(0xFFC458) : Color.black);
        foreach (var item in treasures)
        {
            if (!item.NightLight && night) item.NightLight = MakeCargoLight(item.Model);
            if (item.NightLight) item.NightLight.enabled = night;
        }
    }

    void Update()
    {
        var keys = Keyboard.current;
        if (keys != null)
        {
            if (keys.escapeKey.wasPressedThisFrame)
            {
                if (state == State.Sailing) state = State.Paused;
                else if (state == State.Paused) state = State.Sailing;
            }
            if (state == State.Ready)
            {
                if (keys.digit1Key.wasPressedThisFrame) StartRoute(Route.MorningEasy);
                else if (keys.digit2Key.wasPressedThisFrame) StartRoute(Route.MorningHard);
                else if (keys.digit3Key.wasPressedThisFrame) StartRoute(Route.NightEasy);
                else if (keys.digit4Key.wasPressedThisFrame) StartRoute(Route.NightHard);
            }
            if (keys.enterKey.wasPressedThisFrame)
            {
                if (state == State.Paused) state = State.Sailing;
                else if (state != State.Sailing) ResetRound(State.Sailing);
            }
            if (keys.rKey.wasPressedThisFrame && state != State.Ready)
                ResetRound(State.Sailing);
        }

        float dt = Mathf.Min(Time.deltaTime, .05f);
        if (state == State.Sailing || state == State.Ready)
        {
            clock += dt;
            AnimateLake();
        }
        if (state == State.Sailing)
        {
            elapsed = Mathf.Min(TimeLimit, elapsed + Time.unscaledDeltaTime);
            if (elapsed >= TimeLimit)
            {
                speed = 0;
                state = State.TimedOut;
                Pose();
                return;
            }
            noticeTime = Mathf.Max(0, noticeTime - dt);
            float throttle = 0, steer = 0;
            bool brake = false;
            if (keys != null)
            {
                throttle = Axis(keys.wKey.isPressed || keys.upArrowKey.isPressed,
                    keys.sKey.isPressed || keys.downArrowKey.isPressed);
                steer = Axis(keys.dKey.isPressed || keys.rightArrowKey.isPressed,
                    keys.aKey.isPressed || keys.leftArrowKey.isPressed);
                brake = keys.leftShiftKey.isPressed || keys.rightShiftKey.isPressed;
            }
            Drive(dt, throttle, steer, brake);
            if (state == State.Sailing)
            {
                nearbyTreasure = FindNearbyTreasure();
                if (nearbyTreasure != null && keys != null && keys.spaceKey.wasPressedThisFrame)
                    CollectTreasure(nearbyTreasure);
            }
        }
        Pose();
    }

    static float Axis(bool positive, bool negative) => (positive ? 1 : 0) - (negative ? 1 : 0);

    void Drive(float dt, float throttle, float steer, bool brake)
    {
        float target = brake ? 0 : throttle * (throttle < 0 ? 4 : 15);
        speed = Mathf.MoveTowards(speed, target, dt * (brake ? 21 : 7));
        float previousHeading = heading;
        Vector2 previousForward = Forward();
        heading = Mathf.Repeat(heading + steer * dt * (52 + Mathf.Abs(speed) * 2), 360);
        helm.localRotation = Quaternion.Euler(27, 0, -steer * 40);
        Vector2 forward = Forward();
        Vector2 next = position + forward * (speed * dt);
        Vector2 limited = new(Mathf.Clamp(next.x, -Bounds.x, Bounds.x), Mathf.Clamp(next.y, -Bounds.y, Bounds.y));
        if (next != limited)
        {
            speed = 0;
            if (noticeTime <= 0) Notify("已到湖域邊緣，請轉向", Cream);
        }

        float hazardContact = float.PositiveInfinity;
        foreach (var hazard in hazards)
            if (hazard.Model.gameObject.activeSelf)
                hazardContact = Mathf.Min(hazardContact, HullContact(limited, previousForward, forward,
                    hazard.PreviousPosition, hazard.Position, hazard.Radius));

        float treasureContact = float.PositiveInfinity;
        foreach (var item in treasures)
            if (!item.Collected)
                treasureContact = Mathf.Min(treasureContact, HullContact(limited, previousForward, forward,
                    item.Position, item.Position, TreasureRadius));

        float firstContact = Mathf.Min(hazardContact, treasureContact);
        if (firstContact <= 1)
        {
            bool hitHazard = hazardContact <= treasureContact;
            // Leave a small clearance at the crate so the player can steer or reverse away.
            float stopTime = hitHazard ? firstContact : Mathf.Max(0, firstContact - .025f);
            position = Vector2.Lerp(position, limited, stopTime);
            heading = Mathf.LerpAngle(previousHeading, heading, stopTime);
            speed = 0;
            if (hitHazard) state = State.Lost;
            return;
        }

        position = limited;
    }

    float HullContact(Vector2 next, Vector2 previousForward, Vector2 forward,
        Vector2 obstacleStart, Vector2 obstacleEnd, float obstacleRadius)
    {
        float earliest = float.PositiveInfinity;
        foreach (var (offset, radius) in BoatFootprint)
        {
            Vector2 start = position + previousForward * offset - obstacleStart;
            Vector2 end = next + forward * offset - obstacleEnd;
            earliest = Mathf.Min(earliest, ContactTime(start, end, obstacleRadius + radius));
        }
        return earliest;
    }

    static float ContactTime(Vector2 start, Vector2 end, float radius)
    {
        float distance = start.sqrMagnitude - radius * radius;
        if (distance <= 0) return 0;

        Vector2 delta = end - start;
        float travel = delta.sqrMagnitude;
        float approach = Vector2.Dot(start, delta);
        float discriminant = approach * approach - travel * distance;
        if (approach >= 0 || discriminant < 0) return float.PositiveInfinity;

        return distance / (-approach + Mathf.Sqrt(discriminant));
    }

    Treasure FindNearbyTreasure()
    {
        Vector2 forward = Forward();
        float nearestDistance = PickupRange;
        Treasure nearest = null;
        foreach (var item in treasures)
        {
            if (item.Collected) continue;
            foreach (var (offset, radius) in BoatFootprint)
            {
                Vector2 center = position + forward * offset;
                float gap = Vector2.Distance(center, item.Position) - radius - TreasureRadius;
                if (gap > nearestDistance) continue;
                nearestDistance = gap;
                nearest = item;
            }
        }
        return nearest;
    }

    void CollectTreasure(Treasure item)
    {
        item.Collected = true;
        item.Model.gameObject.SetActive(false);
        item.Marker.gameObject.SetActive(false);
        nearbyTreasure = null;
        haul[item.Kind]++;
        collected++;
        Notify("拾獲 " + Goods[item.Kind], Gold);
        if (collected == treasures.Count) state = State.Won;
    }

    void Notify(string message, Color color)
    {
        notice = message;
        noticeColor = color;
        noticeTime = 2.3f;
    }

    Vector2 Forward() => new(Mathf.Sin(heading * Mathf.Deg2Rad), Mathf.Cos(heading * Mathf.Deg2Rad));

    void Pose()
    {
        boat.position = At(position, Mathf.Sin(clock * 2.5f) * .055f);
        boat.rotation = Quaternion.Euler(Mathf.Sin(clock * 2.4f) * .8f, heading, Mathf.Sin(clock * 1.65f) * 1.1f);
    }

    void AnimateLake()
    {
        foreach (var item in treasures)
        {
            if (item.Collected) continue;
            float phase = clock * 1.65f + item.Position.y;
            item.Model.position = At(item.Position, .17f + Mathf.Sin(phase) * .045f);
            item.Model.rotation = Quaternion.Euler(Mathf.Sin(phase) * 2.5f,
                item.Position.x * 1.3f + Mathf.Sin(phase * .5f) * 8f, Mathf.Cos(phase) * 2f);
        }
        foreach (var hazard in hazards)
        {
            hazard.PreviousPosition = hazard.Position;
            hazard.Position = hazard.Origin;
            if (!hazard.Drifts || !hazard.Model.gameObject.activeSelf) continue;
            float driftRate = hazard.HardOnly ? .72f : .42f;
            float driftWidth = hazard.HardOnly ? 5.2f : 3.6f;
            hazard.Position += Vector2.right * (Mathf.Sin(clock * driftRate + hazard.Origin.y) * driftWidth);
            hazard.Model.position = At(hazard.Position, .12f + Mathf.Sin(clock * 1.9f) * .08f);
            hazard.Model.rotation = Quaternion.Euler(0, 63 + Mathf.Sin(clock * .6f) * 14, 90);
        }
        foreach (var ripple in ripples)
        {
            float pulse = 1 + Mathf.Sin(clock * 2 + ripple.Phase) * .075f;
            ripple.Model.localScale = new Vector3(pulse, 1, pulse);
        }
    }

    static Vector3 At(Vector2 p, float y = 0) => new(p.x, y, p.y);
    static Color Hex(int rgb) => new(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);
    float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

    static Transform Group(string name, Transform parent, Vector3 position)
    {
        var group = new GameObject(name).transform;
        group.SetParent(parent, false);
        group.localPosition = position;
        return group;
    }

    Material Lit(Color paint)
    {
        if (palette.TryGetValue(paint, out var material)) return material;
        material = new Material(Shader.Find("Universal Render Pipeline/Simple Lit"));
        material.SetColor("_BaseColor", paint);
        material.SetFloat("_Smoothness", .16f);
        palette.Add(paint, material);
        return material;
    }

    Transform RenderMesh(string name, Transform parent, Vector3 position, Mesh mesh, Material material)
    {
        var node = Group(name, parent, position);
        node.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        node.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
        return node;
    }

    Transform Shape(PrimitiveType type, string name, Transform parent, Vector3 p, Vector3 scale, Color color)
    {
        var node = GameObject.CreatePrimitive(type);
        Destroy(node.GetComponent<Collider>());
        node.name = name;
        node.transform.SetParent(parent, false);
        node.transform.localPosition = p;
        node.transform.localScale = scale;
        node.GetComponent<MeshRenderer>().sharedMaterial = Lit(color);
        return node.transform;
    }

    Transform Box(Transform parent, Vector3 p, Vector3 scale, int color) =>
        Shape(PrimitiveType.Cube, "木構件", parent, p, scale, Hex(color));

    static Mesh MeshFromTriangles(List<Vector3> vertices)
    {
        var triangles = new int[vertices.Count];
        for (int i = 0; i < triangles.Length; i++) triangles[i] = i;
        var mesh = new Mesh();
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        return mesh;
    }

    Mesh Summit(float width, float height, float depth, int sides, float topWidth)
    {
        var foot = new Vector3[sides];
        var middle = new Vector3[sides];
        var upper = new Vector3[sides];
        for (int i = 0; i < sides; i++)
        {
            float a = i * Mathf.PI * 2 / sides;
            var direction = new Vector3(Mathf.Cos(a) * width, 0, Mathf.Sin(a) * depth);
            foot[i] = direction * Range(.87f, 1.1f);
            middle[i] = direction * Range(.63f, .88f) + Vector3.up * height * Range(.23f, .42f);
            upper[i] = direction * topWidth * Range(.65f, 1.15f) + Vector3.up * height * Range(.78f, 1);
        }
        var vertices = new List<Vector3>();
        for (int i = 0; i < sides; i++)
        {
            int next = (i + 1) % sides;
            vertices.AddRange(new[] { foot[i], middle[i], foot[next], foot[next], middle[i], middle[next],
                middle[i], upper[i], middle[next], middle[next], upper[i], upper[next],
                upper[i], Vector3.up * height, upper[next] });
        }
        return MeshFromTriangles(vertices);
    }

    Transform Ring(Transform parent, Vector3 place, float radius, float thickness, Color color, bool animate = false)
    {
        var points = new List<Vector3>();
        const int sides = 28;
        for (int i = 0; i < sides; i++)
        {
            float a = i * Mathf.PI * 2 / sides, b = (i + 1) * Mathf.PI * 2 / sides;
            Vector3 u = new(Mathf.Cos(a), 0, Mathf.Sin(a));
            Vector3 v = new(Mathf.Cos(b), 0, Mathf.Sin(b));
            points.AddRange(new[] { u * radius, u * (radius - thickness), v * radius,
                v * radius, u * (radius - thickness), v * (radius - thickness) });
        }
        var ring = RenderMesh("水紋", parent, place, MeshFromTriangles(points), Lit(color));
        if (animate) ripples.Add(new Ripple { Model = ring, Phase = place.x + place.z });
        return ring;
    }

    Renderer BuildLake()
    {
        var lakeShader = Resources.Load<Shader>("LakeWater");
        var sheet = GameObject.CreatePrimitive(PrimitiveType.Plane);
        sheet.name = "日月潭湖面";
        sheet.transform.SetParent(scenery, false);
        sheet.transform.localScale = new Vector3(66, 1, 66);
        Destroy(sheet.GetComponent<Collider>());
        var lakeSurface = sheet.GetComponent<MeshRenderer>();
        lakeSurface.sharedMaterial = new Material(lakeShader);
        treasureBeacon = new Material(Lit(Hex(0xFFDA6C)));
        treasureBeacon.EnableKeyword("_EMISSION");

        for (int layer = 0; layer < 3; layer++)
        {
            for (int i = 0; i < 21; i++)
            {
                float angle = (i + layer * .31f) * Mathf.PI * 2 / 21;
                float distance = 145 + layer * 64;
                var place = new Vector3(Mathf.Cos(angle) * distance, -2 - layer * 2, Mathf.Sin(angle) * (distance + 10));
                Color color = Hex(layer == 0 ? 0x53694B : layer == 1 ? 0x537579 : 0x637F8E);
                color *= Range(.85f, 1.15f);
                Mesh profile = Summit(Range(34, 56), Range(20, 43) + layer * 15, Range(30, 49), 9, .18f);
                var mountain = RenderMesh("湖畔山稜", scenery, place,
                    profile, Landscape(color));
                if (layer != 0) continue;
                ForestCanopy(mountain, profile, i);
                for (int j = 0; j < 5; j++)
                {
                    float x = Range(-24, 24);
                    Tree(mountain, new Vector3(x, Range(1, 5), -Mathf.Sign(place.z) * Range(17, 25)), Range(2, 5));
                }
            }
        }

        for (int i = 0; i < 11; i++)
        {
            float angle = i * Mathf.PI * 2 / 11;
            var cloud = Group("薄雲", scenery, new Vector3(Mathf.Cos(angle) * 230, Range(50, 79), Mathf.Sin(angle) * 230));
            for (int j = 0; j < 5; j++)
                RenderMesh("雲朵", cloud, new Vector3((j - 2) * 8, -4, Range(-6, 6)),
                    Summit(Range(9, 15), Range(6, 12), Range(6, 10), 8, .29f), Lit(Hex(0xF4FAE9)));
        }

        Island(new Vector2(25, 41), 12);
        Island(new Vector2(-72, 34), 10);
        Dock(new Vector3(15, 0, -61));
        Dock(new Vector3(-47, 0, 91));

        Vector2[] rocks = { new(-11,-48), new(10,-33), new(-34,-19), new(5,2), new(27,-1),
            new(44,21), new(-29,28), new(-14,54), new(13,64), new(47,69), new(-56,2), new(59,-35) };
        for (int i = 0; i < rocks.Length; i++)
        {
            float radius = Range(1.9f, 3.7f);
            var model = RenderMesh("湖中礁石", scenery, At(rocks[i], -.33f),
                Summit(radius, Range(2, 6.4f), radius, 7, .16f), Lit(Hex(i % 2 == 0 ? 0x627F90 : 0x537586)));
            hazards.Add(new Hazard { Origin = rocks[i], Position = rocks[i], Radius = radius, Model = model });
        }
        foreach (var p in new Vector2[] { new(8,-51), new(-15,-7), new(32,18), new(-37,55), new(6,79), new(42,-38) })
            MakeDriftwood(p, false);
        foreach (var crossing in new Vector2[] { new(-2,-58), new(-2,-13), new(7,33) })
            MakeDriftwood(crossing, true);

        for (int i = 0; i < LongRoute.Length; i++) MakeTreasure(LongRoute[i], i % Goods.Length);
        return lakeSurface;
    }

    void MakeDriftwood(Vector2 p, bool hardOnly)
    {
        var log = Shape(PrimitiveType.Cylinder, "漂流木", scenery, At(p),
            new Vector3(.78f, 2.05f, .78f), Hex(0x985235));
        Shape(PrimitiveType.Cylinder, "木材切面", log, Vector3.up * .98f, new Vector3(.84f, .022f, .84f), Hex(0xD39560));
        Shape(PrimitiveType.Cylinder, "木材切面", log, Vector3.down * .98f, new Vector3(.84f, .022f, .84f), Hex(0xD39560));
        hazards.Add(new Hazard { Origin = p, Position = p, Radius = 2.1f, Model = log, Drifts = true, HardOnly = hardOnly });
    }

    void Tree(Transform parent, Vector3 p, float height)
    {
        Box(parent, p + Vector3.up * height * .16f, new Vector3(.35f, height * .45f, .35f), 0x926247);
        RenderMesh("樹冠", parent, p + Vector3.up * height * .26f,
            Summit(height * .36f, height, height * .34f, 6, .12f), Lit(Hex(random.Next(2) == 0 ? 0x63B465 : 0x338960)));
    }

    void Island(Vector2 center, float radius)
    {
        var island = Group("湖心島", scenery, At(center, -.55f));
        RenderMesh("岩岸", island, Vector3.zero, Summit(radius, 3.3f, radius, 13, .58f), Landscape(Hex(0x626B56)));
        RenderMesh("島上林地", island, Vector3.up * 1.45f,
            Summit(radius * .69f, 2.7f, radius * .72f, 11, .53f), Landscape(Hex(0x596C43)));
        ShoreStones(island, radius);
        for (int i = 0; i < 11; i++)
        {
            float a = i * Mathf.PI * 2 / 11;
            Tree(island, new Vector3(Mathf.Cos(a) * radius * .46f, 2.6f, Mathf.Sin(a) * radius * .46f), Range(2.1f, 4.8f));
        }
        var pavilion = Group("湖心涼亭", island, Vector3.up * 4.1f);
        for (int x = -1; x <= 1; x += 2)
        for (int z = -1; z <= 1; z += 2)
            Box(pavilion, new Vector3(x * 1.4f, 1.1f, z * 1.4f), new Vector3(.27f, 2.4f, .27f), 0xBB5A45);
        RenderMesh("涼亭瓦頂", pavilion, Vector3.up * 2.25f,
            Summit(2.4f, 1.7f, 2.4f, 8, .2f), Lit(Hex(0x384D68)));
        hazards.Add(new Hazard { Origin = center, Position = center, Radius = radius, Model = island });
    }

    void Dock(Vector3 p)
    {
        var dock = Group("湖畔木棧橋", scenery, p);
        for (int i = 0; i < 16; i++)
        {
            float z = i * .73f;
            Timber(dock, new Vector3(0, .65f, z), new Vector3(3.6f, .21f, .7f),
                i % 3 == 0 ? 0x93795D : 0xB79972);
            if (i % 3 != 0) continue;
            for (int side = -1; side <= 1; side += 2)
                Box(dock, new Vector3(side * 1.52f, .44f, z), new Vector3(.28f, 2.35f, .28f), 0x9C6046);
        }
        DockDetails(dock);
        for (int side = -1; side <= 1; side += 2)
            Box(dock, new Vector3(side * 1.52f, 1.43f, 5.5f), new Vector3(.17f, .16f, 11.4f), 0xE0AC79);
        for (int i = 0; i < 4; i++)
        {
            Vector3 center = p + Vector3.forward * (1 + i * 3.05f);
            var area = new Vector2(center.x, center.z);
            hazards.Add(new Hazard { Origin = area, Position = area, Radius = 1.85f, Model = dock });
        }
    }

    void MakeTreasure(Vector2 p, int kind)
    {
        var model = Group(Goods[kind], scenery, At(p));
        BuildCrate(model, kind);
        var markerRing = Ring(scenery, At(p, .06f), 1.45f, .055f, Hex(0xD6C995), true);
        treasures.Add(new Treasure { Position = p, Model = model, Marker = markerRing, Kind = kind });
    }

    void BuildBoat()
    {
        boat = Group("玩家木船", transform, Vector3.zero);
        var rim = new Vector3[]
        {
            new(-1.55f,.67f,-2), new(-1.67f,.71f,.39f), new(-1.37f,.79f,2.68f),
            new(0,1.08f,4.35f), new(1.37f,.79f,2.68f), new(1.67f,.71f,.39f),
            new(1.55f,.67f,-2)
        };
        var shell = new List<Vector3>();
        var deck = new List<Vector3>();
        for (int i = 0; i < rim.Length; i++)
        {
            Vector3 a = rim[i], b = rim[(i + 1) % rim.Length];
            Vector3 c = new(a.x * .77f, -.35f, a.z * .88f);
            Vector3 d = new(b.x * .77f, -.35f, b.z * .88f);
            shell.AddRange(new[] { a, c, b, b, c, d });
            deck.AddRange(new[] { a, b, new Vector3(0, .61f, .65f) });
            var rail = Box(boat, (a + b) * .5f + Vector3.up * .04f,
                new Vector3(.15f, .17f, Vector3.Distance(a, b)), 0xF2B374);
            rail.localRotation = Quaternion.LookRotation(b - a);
        }
        RenderMesh("船身", boat, Vector3.zero, MeshFromTriangles(shell), Lit(Hex(0xB0613F)));
        var timber = Lit(Hex(0xD48750));
        RenderMesh("船甲板", boat, Vector3.zero, MeshFromTriangles(deck), timber);
        for (int i = -4; i <= 4; i++)
        {
            float x = i * .292f;
            Box(boat, new Vector3(x, .688f, 1.29f), new Vector3(.28f, .075f, 2.78f - Mathf.Abs(x) * .56f),
                i % 2 == 0 ? 0xDB955B : 0xCC844F);
        }
        Box(boat, new Vector3(0, .79f, .34f), new Vector3(2.76f, .19f, .45f), 0x9D5D44);
        Box(boat, new Vector3(0, 1.02f, .32f), new Vector3(.5f, .5f, .37f), 0xB97D53);
        helm = Group("方向舵輪", boat, new Vector3(0, 1.2f, .12f));
        for (int i = 0; i < 12; i++)
        {
            float direction = i * 30 * Mathf.Deg2Rad;
            var segment = Box(helm, new Vector3(Mathf.Cos(direction), Mathf.Sin(direction), 0) * .37f,
                new Vector3(.08f, .208f, .11f), 0x603E35);
            segment.localRotation = Quaternion.Euler(0, 0, i * 30);
            if (i % 3 == 0)
            {
                var spoke = Box(helm, new Vector3(Mathf.Cos(direction), Mathf.Sin(direction), 0) * .18f,
                    new Vector3(.36f, .04f, .064f), 0xE9B87A);
                spoke.localRotation = Quaternion.Euler(0, 0, i * 30);
            }
        }
        Shape(PrimitiveType.Sphere, "黃銅舵心", helm, Vector3.zero, new Vector3(.19f, .19f, .15f), Gold);
        Box(boat, new Vector3(0, 1.21f, 3.81f), new Vector3(.15f, .36f, .16f), 0x87553A);
        Box(boat, new Vector3(0, 1.41f, 3.81f), new Vector3(.39f, .09f, .15f), 0xF5C884);
    }

    void OnGUI()
    {
        white = Texture2D.whiteTexture;
        if (textStyle == null)
        {
            textStyle = new GUIStyle(GUI.skin.label) { font = font, richText = false };
            buttonStyle = new GUIStyle(GUI.skin.button) { font = font, fontSize = 20, fontStyle = FontStyle.Bold };
            buttonStyle.normal.background = buttonStyle.hover.background = buttonStyle.active.background = white;
            buttonStyle.normal.textColor = buttonStyle.hover.textColor = buttonStyle.active.textColor = Ink;
        }
        float scale = Mathf.Min(Screen.width / 900f, Screen.height / 570f);
        if (scale <= 0) return;
        Matrix4x4 previous = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
        float w = Screen.width / scale, h = Screen.height / scale;

        if (state != State.Ready) DrawHud(w, h);
        if (state != State.Sailing) DrawMenu(w, h);
        GUI.matrix = previous;
    }

    void DrawHud(float w, float h)
    {
        float progressX = w - 318;
        Fill(new Rect(progressX, 22, 294, 111), Ink);
        Fill(new Rect(progressX, 22, 4, 111), Gold);
        Label(new Rect(progressX + 17, 32, 245, 29), RouteNames[(int)selectedRoute] + "航線", 21, Cream, true);
        Label(new Rect(progressX + 17, 66, 258, 28), $"寶物  {collected} / {treasures.Count}", 17, Cream);
        Fill(new Rect(progressX + 20, 106, 252, 5), Hex(0x3B6669));
        Fill(new Rect(progressX + 20, 106, 252f * collected / treasures.Count, 5), Gold);

        Rect map = new(24, 22, 175, 214);
        Fill(map, Ink);
        Label(new Rect(map.x + 12, map.y + 4, 151, 22), "湖域小圖", 14, Cream, true);
        Rect chart = new(map.x + 12, map.y + 30, 151, 148);
        Fill(chart, Hex(0x246774));
        const float markerInset = 20f;
        float chartScale = Mathf.Min((chart.width - 2 * markerInset) / (2 * Bounds.x),
            (chart.height - 2 * markerInset) / (2 * Bounds.y));
        Vector2 Plot(Vector2 world) => chart.center + new Vector2(world.x, -world.y) * chartScale;
        Vector2 prior = Plot(Harbor);
        foreach (var item in treasures)
        {
            Vector2 next = Plot(item.Position);
            Vector2 segment = next - prior;
            Matrix4x4 previousMatrix = GUI.matrix;
            float angle = Mathf.Atan2(segment.y, segment.x) * Mathf.Rad2Deg;
            GUI.matrix = previousMatrix * Matrix4x4.TRS(prior, Quaternion.Euler(0, 0, angle), Vector3.one);
            Fill(new Rect(0, -.75f, segment.magnitude, 1.5f), Hex(0x569398));
            GUI.matrix = previousMatrix;
            prior = next;
        }
        foreach (var hazard in hazards)
        {
            if (!hazard.Model.gameObject.activeSelf) continue;
            Vector2 p = Plot(hazard.Position);
            float size = Mathf.Max(3, hazard.Radius * 1.19f);
            Fill(new Rect(p.x - size / 2, p.y - size / 2, size, size), Hex(0x74A5A0));
        }
        foreach (var item in treasures)
        {
            if (item.Collected) continue;
            Vector2 p = Plot(item.Position);
            Fill(new Rect(p.x - 2.5f, p.y - 2.5f, 5, 5), Gold);
        }
        Vector2 here = Plot(position);
        var old = GUI.matrix;
        // Rotate in chart coordinates before applying the HUD's screen scale.
        GUI.matrix = old * Matrix4x4.TRS(here, Quaternion.Euler(0, 0, heading), Vector3.one);
        Rect arrow = new(-13, -13, 26, 26);
        Label(arrow, "▲", 17, Color.white, true, TextAnchor.MiddleCenter);
        GUI.matrix = old;
        Label(new Rect(map.x + 12, map.y + 181, 76, 25), "▲ 你的船", 14, Color.white);
        Fill(new Rect(map.x + 96, map.y + 191, 6, 6), Gold);
        Label(new Rect(map.x + 108, map.y + 181, 49, 25), "寶物", 14, Gold);

        Fill(new Rect(24, h - 58, 494, 36), Ink);
        Label(new Rect(38, h - 57, 476, 33), "WASD 駕船   Shift 煞船   空白鍵 收藏   Esc 暫停", 15, Cream);
        Fill(new Rect(w - 228, h - 58, 204, 36), Ink);
        Label(new Rect(w - 218, h - 57, 64, 33), $"{Mathf.Abs(speed) * 1.944f:00} 節", 16, Cream,
            align: TextAnchor.MiddleCenter);
        var timerColor = elapsed >= TimeLimit - 30 ? Hex(0xFF9879) : Cream;
        Label(new Rect(w - 155, h - 57, 121, 33), $"剩餘 {TimeText(Mathf.CeilToInt(TimeLimit - elapsed))}",
            16, timerColor, true, TextAnchor.MiddleCenter);
        if (state == State.Sailing && nearbyTreasure != null)
        {
            Fill(new Rect(w / 2 - 160, h * .66f, 320, 43), Ink);
            Label(new Rect(w / 2 - 160, h * .66f, 320, 43),
                "按空白鍵收藏 " + Goods[nearbyTreasure.Kind], 20, Gold, true, TextAnchor.MiddleCenter);
        }
        else if (noticeTime > 0 && state == State.Sailing)
        {
            Fill(new Rect(w / 2 - 142, h * .66f, 284, 43), Ink);
            Label(new Rect(w / 2 - 142, h * .66f, 284, 43), notice, 21, noticeColor, true, TextAnchor.MiddleCenter);
        }
    }

    static string TimeText(int seconds) => $"{seconds / 60:00}:{seconds % 60:00}";

    void DrawMenu(float w, float h)
    {
        if (state == State.Ready)
        {
            Rect card = new(32, (h - 370) * .52f, 478, 370);
            Fill(card, Ink);
            Fill(new Rect(card.x, card.y, card.width, 4), Gold);
            float x = card.x + 27, y = card.y;
            Label(new Rect(x, y + 18, 410, 26), "日月潭・湖上尋寶", 17, Gold, true);
            Label(new Rect(x - 2, y + 48, 410, 56), "選擇出航路線", 39, Cream, true);
            Label(new Rect(x, y + 105, 420, 27), "限時 3 分鐘，集滿 9 件寶物。", 17, Cream);
            for (int i = 0; i < RouteNames.Length; i++)
            {
                float left = x + (i % 2) * 214;
                float top = y + 148 + (i / 2) * 76;
                bool shortRoute = i % 2 == 1;
                string distance = shortRoute ? "近路・礁石與漂流木" : "遠路・水域開闊";
                if (Button(new Rect(left, top, 202, 43), $"{i + 1}  {RouteNames[i]}")) StartRoute((Route)i);
                Label(new Rect(left, top + 43, 202, 23), distance, 14, Cream, align: TextAnchor.MiddleCenter);
            }
            Label(new Rect(x, y + 310, 424, 25), "WASD 或方向鍵駕船，Shift 煞船", 15, Cream);
            Label(new Rect(x, y + 335, 424, 23), "靠近後按空白鍵收藏，撞船即結束。", 15, Cream);
            return;
        }

        Fill(new Rect(0, 0, w, h), new Color(.015f, .095f, .11f, .47f));
        Rect dialog = new((w - 420) * .5f, (h - 250) * .5f, 420, 250);
        Fill(dialog, Ink);
        Fill(new Rect(dialog.x, dialog.y, dialog.width, 4), Gold);
        bool paused = state == State.Paused;
        string title = state switch
        {
            State.Paused => "航程暫停",
            State.Won => "尋寶完成！",
            State.TimedOut => "時間到，航程結束",
            _ => "撞到障礙物，航程結束"
        };
        Label(new Rect(dialog.x, dialog.y + 23, dialog.width, 49), title, 35, Cream, true, TextAnchor.MiddleCenter);
        Label(new Rect(dialog.x, dialog.y + 85, dialog.width, 34),
            $"紅茶 {haul[0]}/3   香菇 {haul[1]}/3   咖啡 {haul[2]}/3", 19, Gold, true, TextAnchor.MiddleCenter);
        Label(new Rect(dialog.x, dialog.y + 120, dialog.width, 30),
            $"航行時間  {TimeText((int)elapsed)}", 16, Cream, align: TextAnchor.MiddleCenter);
        if (Button(new Rect(dialog.x + 23, dialog.y + 175, 178, 48), paused ? "繼續航行" : "重玩此路線"))
        {
            if (paused) state = State.Sailing;
            else ResetRound(State.Sailing);
        }
        if (Button(new Rect(dialog.x + 219, dialog.y + 175, 178, 48), "選擇路線"))
            ResetRound(State.Ready);
    }

    bool Button(Rect rect, string text)
    {
        var old = GUI.backgroundColor;
        GUI.backgroundColor = rect.Contains(Event.current.mousePosition) ? Cream : Gold;
        bool clicked = GUI.Button(rect, text, buttonStyle);
        GUI.backgroundColor = old;
        return clicked;
    }

    void Label(Rect rect, string text, int size, Color color, bool bold = false, TextAnchor align = TextAnchor.MiddleLeft)
    {
        textStyle.fontSize = size;
        textStyle.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        textStyle.alignment = align;
        textStyle.normal.textColor = color;
        GUI.Label(rect, text, textStyle);
    }

    void Fill(Rect rect, Color color)
    {
        var old = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, white);
        GUI.color = old;
    }
}
