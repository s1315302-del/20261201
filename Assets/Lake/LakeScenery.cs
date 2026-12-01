using System.Collections.Generic;
using UnityEngine;

public sealed partial class LakeGame
{
    readonly Dictionary<int, Material> timberMaterials = new();
    Texture2D woodGrain;
    Material crateLettering;

    Material Landscape(Color color)
    {
        var material = new Material(Resources.Load<Shader>("LakeLandscape"));
        material.SetColor("_BaseColor", color);
        return material;
    }

    void ForestCanopy(Transform ridge, Mesh profile, int seed)
    {
        var rng = new System.Random(6031 + seed);
        Vector3[] points = profile.vertices;
        int[] triangles = profile.triangles;
        var trees = new[] { new List<Vector3>(), new List<Vector3>(), new List<Vector3>() };
        Vector3 lakeward = -new Vector3(ridge.position.x, 0, ridge.position.z).normalized;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            Vector3 a = points[triangles[i]], b = points[triangles[i + 1]], c = points[triangles[i + 2]];
            Vector3 normal = Vector3.Cross(b - a, c - a);
            if (normal.normalized.y < .42f || Vector3.Dot((a + b + c) / 3, lakeward) < -7) continue;
            int count = Mathf.CeilToInt(normal.magnitude * .041f);
            for (int j = 0; j < count; j++)
            {
                float u = (float)rng.NextDouble(), v = (float)rng.NextDouble();
                if (u + v > 1) { u = 1 - u; v = 1 - v; }
                Vector3 ground = a + (b - a) * u + (c - a) * v;
                if (ground.y + ridge.position.y < .8f) continue;
                float size = Mathf.Lerp(.75f, 2.25f, (float)rng.NextDouble());
                var batch = trees[rng.Next(trees.Length)];
                AddCrown(batch, ground + Vector3.up * size * .34f, new Vector3(size, size * .83f, size));
                AddCrown(batch, ground + new Vector3(size * .26f, size * .82f, -size * .18f),
                    new Vector3(size * .62f, size * .49f, size * .65f));
            }
        }
        int[] leaves = { 0x3F5840, 0x526845, 0x61734A };
        for (int i = 0; i < trees.Length; i++)
            if (trees[i].Count > 0)
                RenderMesh("湖岸次生林", ridge, Vector3.zero, MeshFromTriangles(trees[i]), Lit(Hex(leaves[i])));
    }

    static void AddCrown(List<Vector3> vertices, Vector3 center, Vector3 scale)
    {
        const int sides = 6;
        Vector3 top = center + new Vector3(scale.x * .16f, scale.y, scale.z * .08f);
        Vector3 bottom = center - Vector3.up * scale.y;
        for (int i = 0; i < sides; i++)
        {
            float a = i * Mathf.PI * 2 / sides;
            float b = (i + 1) * Mathf.PI * 2 / sides;
            Vector3 p = center + new Vector3(Mathf.Cos(a) * scale.x, Mathf.Sin(a * 2) * scale.y * .22f, Mathf.Sin(a) * scale.z);
            Vector3 q = center + new Vector3(Mathf.Cos(b) * scale.x, Mathf.Sin(b * 2) * scale.y * .22f, Mathf.Sin(b) * scale.z);
            vertices.Add(p);
            vertices.Add(top);
            vertices.Add(q);
            vertices.Add(q);
            vertices.Add(bottom);
            vertices.Add(p);
        }
    }

    void ShoreStones(Transform island, float radius)
    {
        var rocks = new List<Vector3>();
        for (int i = 0; i < 37; i++)
        {
            float angle = i * 2.39996f;
            float shore = radius * (.78f + Mathf.Sin(i * 2.17f) * .07f);
            var center = new Vector3(Mathf.Cos(angle) * shore, .78f + Mathf.Sin(i * .63f) * .22f,
                Mathf.Sin(angle) * shore);
            float size = .43f + .19f * Mathf.Sin(i * .77f);
            AddCrown(rocks, center, new Vector3(size * 1.35f, size * .55f, size));
        }
        RenderMesh("岸邊礫石", island, Vector3.zero, MeshFromTriangles(rocks), Lit(Hex(0x817C70)));
    }

    Transform Timber(Transform parent, Vector3 position, Vector3 size, int tint)
    {
        if (!timberMaterials.TryGetValue(tint, out var material) || !material)
        {
            if (!woodGrain) woodGrain = MakeWoodGrain();
            material = new Material(Lit(Hex(tint)));
            material.SetTexture("_BaseMap", woodGrain);
            timberMaterials[tint] = material;
        }
        var plank = Box(parent, position, size, tint);
        plank.GetComponent<MeshRenderer>().sharedMaterial = material;
        return plank;
    }

    static Texture2D MakeWoodGrain()
    {
        const int side = 128;
        var texture = new Texture2D(side, side, TextureFormat.RGBA32, true) { name = "風化木紋" };
        var pixels = new Color32[side * side];
        for (int y = 0; y < side; y++)
        for (int x = 0; x < side; x++)
        {
            float u = (float)x / side, v = (float)y / side;
            float warp = Mathf.PerlinNoise(u * 3.5f, v * 6 + 2) * .17f;
            float fiber = Mathf.PerlinNoise(u * 6 + 5, (v + warp) * 85);
            float growth = Mathf.Sin((v + warp) * 142 + Mathf.Sin(u * 6) * 2);
            byte shade = (byte)Mathf.Clamp(225 + fiber * 24 + growth * 15, 0, 255);
            pixels[y * side + x] = new Color32(shade, shade, shade, 255);
        }
        texture.SetPixels32(pixels);
        texture.Apply(true, true);
        return texture;
    }

    void DockDetails(Transform dock)
    {
        for (int i = 0; i < 5; i++)
        {
            float z = 1.1f + i * 2.14f;
            foreach (int side in new[] { -1, 1 })
            {
                var fender = Shape(PrimitiveType.Sphere, "碼頭橡膠護舷", dock,
                    new Vector3(side * 1.81f, .35f, z), new Vector3(.24f, .61f, .37f), Hex(0x303638));
                fender.localRotation = Quaternion.Euler(side * 9f, 0, 0);
            }
            Timber(dock, new Vector3(0, .16f, z), new Vector3(3.35f, .28f, .32f), 0x6C5949);
        }
    }

    void BuildCrate(Transform model, int kind)
    {
        int accent = kind == 0 ? 0x863B2E : kind == 1 ? 0x516347 : 0x485B66;
        // Keep the physical crate within the existing pickup and collision profile.
        Box(model, new Vector3(0, -.235f, 0), new Vector3(1.45f, .17f, 1.21f), 0x70513A);
        for (int row = 0; row < 3; row++)
        {
            float y = -.255f + row * .196f;
            int wood = row == 1 ? 0xA67B52 : 0xB48760;
            for (int side = -1; side <= 1; side += 2)
            {
                Timber(model, new Vector3(0, y, side * .62f), new Vector3(1.51f, .184f, .08f), wood);
                Timber(model, new Vector3(side * .735f, y, 0), new Vector3(.078f, .184f, 1.19f), wood);
            }
        }
        for (int side = -1; side <= 1; side += 2)
        {
            Timber(model, new Vector3(side * .735f, .245f, 0), new Vector3(.106f, .078f, 1.29f), 0x8E6B4C);
            Timber(model, new Vector3(0, .245f, side * .622f), new Vector3(1.36f, .078f, .103f), 0xA78661);
            Timber(model, new Vector3(side * .58f, -.033f, -.67f), new Vector3(.105f, .58f, .047f), 0x8E6B4C);
            Timber(model, new Vector3(side * .58f, -.033f, .67f), new Vector3(.105f, .58f, .047f), 0x8E6B4C);
            Box(model, new Vector3(side * .78f, .08f, 0), new Vector3(.045f, .065f, .38f), 0x363733);
            CrateLabel(model, kind, accent, side);
        }

        PlaceCargo(model, kind);
        Box(model, new Vector3(0, -.216f, -.685f), new Vector3(.15f, .17f, .038f), 0x434542);
        var light = Shape(PrimitiveType.Cylinder, "黃銅定位燈", model, new Vector3(.69f, .322f, .52f),
            new Vector3(.106f, .078f, .106f), Hex(0xD6AA5F));
        light.GetComponent<MeshRenderer>().sharedMaterial = treasureBeacon;
    }

    Light MakeCargoLight(Transform crate)
    {
        var light = Group("夜航貨箱暖光", crate, new Vector3(0, 1.48f, -.4f)).gameObject.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = Hex(0xFFE2AB);
        light.intensity = .85f;
        light.range = 2.65f;
        light.shadows = LightShadows.None;
        return light;
    }

    void PlaceCargo(Transform crate, int kind)
    {
        // Enlarge the contents above the rim while leaving the floating crate at its original size.
        Transform cargo = Group("立體貨物", crate, Vector3.up * .08f);
        cargo.localScale = new Vector3(1.14f, 1.58f, 1.14f);
        switch (kind)
        {
            case 0:
                TeaTin(cargo, new Vector3(-.29f, .31f, .02f), 1f);
                TeaTin(cargo, new Vector3(.32f, .22f, .19f), .76f);
                break;
            case 1:
                Shiitake(cargo, new Vector3(-.34f, .35f, .06f), 1f, 16);
                Shiitake(cargo, new Vector3(.33f, .29f, .14f), .83f, -21);
                Shiitake(cargo, new Vector3(.035f, .17f, -.33f), .61f, 27);
                break;
            case 2:
                CoffeeSack(cargo, new Vector3(-.24f, .25f, .05f), .93f);
                CoffeeSack(cargo, new Vector3(.34f, .16f, -.12f), .69f);
                break;
        }
    }

    void TeaTin(Transform cargo, Vector3 p, float scale)
    {
        var tin = Group("紅玉紅茶罐", cargo, p);
        tin.localScale = Vector3.one * scale;
        Shape(PrimitiveType.Cylinder, "紅茶罐身", tin, Vector3.zero,
            new Vector3(.53f, .45f, .53f), Hex(0x94372C));
        Shape(PrimitiveType.Cylinder, "黃銅罐底", tin, Vector3.down * .43f,
            new Vector3(.544f, .035f, .544f), Hex(0xBC9653));
        Shape(PrimitiveType.Cylinder, "黃銅罐蓋", tin, Vector3.up * .44f,
            new Vector3(.56f, .052f, .56f), Hex(0xD2AD60));
        Shape(PrimitiveType.Cylinder, "茶罐蓋面", tin, Vector3.up * .493f,
            new Vector3(.435f, .013f, .435f), Hex(0x632E26));

        for (int side = -1; side <= 1; side += 2)
        {
            Box(tin, new Vector3(0, 0, side * .262f), new Vector3(.285f, .38f, .02f), 0xCCB282);
            for (int leaf = -1; leaf <= 1; leaf += 2)
            {
                var blade = Shape(PrimitiveType.Sphere, "茶葉圖樣", tin,
                    new Vector3(leaf * .044f, .018f, side * .278f), new Vector3(.054f, .146f, .012f), Hex(0x52623E));
                blade.localRotation = Quaternion.Euler(0, 0, leaf * -34);
            }
        }
    }

    void Shiitake(Transform cargo, Vector3 p, float scale, float lean)
    {
        var mushroom = Group("香菇", cargo, p);
        mushroom.localRotation = Quaternion.Euler(5, 0, lean);
        mushroom.localScale = Vector3.one * scale;
        Shape(PrimitiveType.Cylinder, "香菇菌柄", mushroom, Vector3.down * .23f,
            new Vector3(.18f, .34f, .18f), Hex(0xCDB896));
        Shape(PrimitiveType.Sphere, "香菇菌褶", mushroom, Vector3.down * .018f,
            new Vector3(.69f, .126f, .65f), Hex(0xE0C9A6));
        Shape(PrimitiveType.Sphere, "香菇菌傘", mushroom, Vector3.up * .086f,
            new Vector3(.74f, .305f, .69f), Hex(0x76482E));
        for (int i = 0; i < 7; i++)
        {
            float angle = i * 2.39996f;
            float radius = .082f + .018f * i;
            var fleck = Shape(PrimitiveType.Sphere, "香菇傘面斑紋", mushroom,
                new Vector3(Mathf.Cos(angle) * radius, .224f - radius * radius * .65f, Mathf.Sin(angle) * radius),
                new Vector3(.045f, .017f, .026f), Hex(0xB38C60));
            fleck.localRotation = Quaternion.Euler(0, angle * Mathf.Rad2Deg, 0);
        }
    }

    void CoffeeSack(Transform cargo, Vector3 p, float scale)
    {
        var sack = Group("咖啡豆麻袋", cargo, p);
        sack.localScale = Vector3.one * scale;
        Shape(PrimitiveType.Sphere, "麻袋袋身", sack, Vector3.down * .09f,
            new Vector3(.76f, .84f, .72f), Hex(0x9A7753));
        Shape(PrimitiveType.Sphere, "翻折袋口", sack, Vector3.up * .255f,
            new Vector3(.622f, .172f, .58f), Hex(0xC3A77A));
        Shape(PrimitiveType.Sphere, "袋內咖啡豆", sack, Vector3.up * .303f,
            new Vector3(.51f, .127f, .475f), Hex(0x513320));
        for (int i = 0; i < 13; i++)
        {
            float angle = i * 2.39996f;
            float radius = .052f * Mathf.Sqrt(i);
            var bean = Group("烘焙咖啡豆", sack, new Vector3(Mathf.Cos(angle) * radius,
                .363f - radius * radius * .55f, Mathf.Sin(angle) * radius));
            bean.localRotation = Quaternion.Euler(0, angle * Mathf.Rad2Deg, 0);
            int brown = i % 2 == 0 ? 0x875135 : 0x6B3E29;
            Shape(PrimitiveType.Sphere, "咖啡豆", bean, Vector3.zero,
                new Vector3(.076f, .043f, .113f), Hex(brown));
            Shape(PrimitiveType.Sphere, "咖啡豆中線", bean, Vector3.up * .019f,
                new Vector3(.011f, .007f, .079f), Hex(0x422618));
        }
    }

    void CrateLabel(Transform model, int kind, int accent, int side)
    {
        Box(model, new Vector3(0, .075f, side * .671f), new Vector3(.74f, .23f, .027f), accent);
        if (!font) return;
        var label = Group("貨物標牌", model, new Vector3(0, .078f, side * .689f));
        label.localRotation = Quaternion.Euler(0, side > 0 ? 180 : 0, 0);
        var text = label.gameObject.AddComponent<TextMesh>();
        text.font = font;
        text.text = Goods[kind];
        text.fontSize = 64;
        text.characterSize = .042f;
        text.anchor = TextAnchor.MiddleCenter;
        text.alignment = TextAlignment.Center;
        text.color = Hex(0xF4E4BC);
        if (!crateLettering)
            crateLettering = new Material(Resources.Load<Shader>("LakeCargoLabel"));
        crateLettering.mainTexture = font.material.mainTexture;
        label.GetComponent<MeshRenderer>().sharedMaterial = crateLettering;
    }
}
