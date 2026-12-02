using System.Collections.Generic;
using UnityEngine;

namespace RefereeGame.Game
{
    /// <summary>야간 경기장. 관중석과 광고판 그림은 코드로 생성한다(실제 구단·상표 없음).</summary>
    public sealed class Stadium
    {
        readonly List<Material> boards = new List<Material>();

        public Stadium(Transform parent)
        {
            var random = new System.Random(11);
            var crowd = CrowdTexture(random);
            var concrete = new Color(0.16f, 0.17f, 0.2f);

            // 네 면의 관중석: 앞쪽 광고판, 비스듬한 관중, 지붕
            for (int side = 0; side < 4; side++)
            {
                var stand = new GameObject("Stand " + side).transform;
                stand.SetParent(parent, false);
                stand.localRotation = Quaternion.Euler(0, side * 90f, 0);
                float distance = side % 2 == 0 ? 42f : 34f;
                float width = side % 2 == 0 ? 78f : 94f;

                var seats = Panel(stand, new Vector3(0, 6.2f, distance + 5f), new Vector2(width, 13.5f), crowd, new Vector2(width / 22f, 1f));
                seats.localRotation = Quaternion.Euler(32f, 0, 0);
                Shapes.Make(PrimitiveType.Cube, stand, new Vector3(0, 13.2f, distance + 8f), new Vector3(width, 0.5f, 9f), concrete);

                var board = Panel(stand, new Vector3(0, 0.55f, distance - 1f), new Vector2(width - 6f, 1.1f), BoardTexture(random), new Vector2(width / 24f, 1f));
                boards.Add(board.GetComponent<Renderer>().material);
            }

            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    FloodLight(parent, new Vector3(x * 36f, 0, z * 40f));
        }

        public void Animate(float time)
        {
            for (int i = 0; i < boards.Count; i++)
                boards[i].mainTextureOffset = new Vector2(time * 0.05f, 0);
        }

        static void FloodLight(Transform parent, Vector3 at)
        {
            Shapes.Make(PrimitiveType.Cylinder, parent, at + Vector3.up * 9f, new Vector3(0.4f, 9f, 0.4f), new Color(0.3f, 0.3f, 0.34f));
            var head = new GameObject("Lamps").transform;
            head.SetParent(parent, false);
            head.localPosition = at + Vector3.up * 18.5f;
            head.localRotation = Quaternion.LookRotation(new Vector3(-at.x, 0, -at.z));
            // 1보다 밝은 색(HDR)이라 블룸이 번진다.
            var glow = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = new Color(3.2f, 3.1f, 2.8f) };
            for (int i = -2; i <= 2; i++)
                for (int j = 0; j < 3; j++)
                    Shapes.Make(PrimitiveType.Sphere, head, new Vector3(i * 0.9f, j * 0.8f, 0), Vector3.one * 0.6f, Color.white)
                        .GetComponent<Renderer>().sharedMaterial = glow;
        }

        static Transform Panel(Transform parent, Vector3 position, Vector2 size, Texture2D texture, Vector2 tiling)
        {
            var quad = Shapes.Make(PrimitiveType.Quad, parent, position, new Vector3(size.x, size.y, 1), Color.white);
            quad.GetComponent<Renderer>().material = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { mainTexture = texture, mainTextureScale = tiling };
            return quad;
        }

        static Texture2D CrowdTexture(System.Random random)
        {
            var texture = new Texture2D(256, 128) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Repeat };
            var shirts = new[]
            {
                new Color(0.55f, 0.1f, 0.12f), new Color(0.1f, 0.2f, 0.5f), new Color(0.7f, 0.7f, 0.72f),
                new Color(0.12f, 0.12f, 0.14f), new Color(0.5f, 0.45f, 0.2f),
            };
            for (int y = 0; y < 128; y++)
                for (int x = 0; x < 256; x++)
                    texture.SetPixel(x, y, new Color(0.07f, 0.07f, 0.09f));

            for (int row = 0; row < 16; row++)
                for (int column = 0; column < 51; column++)
                {
                    if (random.Next(100) < 6) continue;   // 빈자리
                    int x = column * 5 + row % 2 * 2, y = row * 8;
                    var shirt = shirts[random.Next(shirts.Length)] * (0.6f + (float)random.NextDouble() * 0.5f);
                    shirt.a = 1;
                    for (int dx = 0; dx < 4; dx++)
                        for (int dy = 0; dy < 4; dy++) texture.SetPixel(x + dx, y + dy, shirt);
                    var face = new Color(0.75f, 0.57f, 0.45f) * (0.5f + (float)random.NextDouble() * 0.5f);
                    face.a = 1;
                    for (int dx = 1; dx < 3; dx++)
                        for (int dy = 4; dy < 6; dy++) texture.SetPixel(x + dx, y + dy, face);
                }
            texture.Apply();
            return texture;
        }

        static Texture2D BoardTexture(System.Random random)
        {
            var texture = new Texture2D(256, 16) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            var colors = new[] { new Color(0.8f, 0.1f, 0.2f), new Color(0.05f, 0.3f, 0.7f), new Color(0.0f, 0.5f, 0.35f), new Color(0.4f, 0.1f, 0.55f) };
            int offset = random.Next(colors.Length);
            for (int x = 0; x < 256; x++)
            {
                var back = colors[(x / 64 + offset) % colors.Length];
                for (int y = 0; y < 16; y++)
                {
                    // 글자처럼 보이는 가상의 무늬
                    bool mark = x % 64 > 10 && x % 64 < 54 && y > 4 && y < 12 && (x / 3 + y / 3) % 3 != 0 && x % 11 != 0;
                    texture.SetPixel(x, y, mark ? Color.white : back);
                }
            }
            texture.Apply();
            return texture;
        }
    }
}
