using System.Collections.Generic;
using UnityEngine;

namespace RefereeGame.Game
{
    /// <summary>야간 경기장. 관중석과 광고판은 코드로 생성한다(실제 구단·상표 없음).</summary>
    public sealed class Stadium
    {
        readonly List<Material> boards = new List<Material>();

        public Stadium(Transform parent)
        {
            var random = new System.Random(11);
            var concrete = new Color(0.16f, 0.17f, 0.2f);

            // 네 면의 관중석: 앞쪽 광고판, 2층 계단식 관중석, 지붕. 0은 +z, 1은 +x, 2는 -z, 3은 -x
            for (int side = 0; side < 4; side++)
            {
                var stand = new GameObject("Stand " + side).transform;
                stand.SetParent(parent, false);
                stand.localRotation = Quaternion.Euler(0, side * 90f, 0);
                bool end = side % 2 == 0;
                float distance = end ? 42f : 34f;
                float width = end ? 68f : 84f;      // 모서리에서 옆면과 겹치지 않는 폭

                // 홍룡 응원석은 경기장의 -z 쪽 절반, 청해는 +z 쪽 절반이다.
                var turn = stand.localRotation;
                CrowdStand.Build(stand, distance, width, x => (turn * new Vector3(x, 0, distance)).z < 0 ? 0 : 1, 100 + side);

                Shapes.Make(PrimitiveType.Cube, stand, new Vector3(0, CrowdStand.Top + 4f, distance + CrowdStand.Depth - 4f), new Vector3(width, 0.5f, 9f), concrete);

                var board = Panel(stand, new Vector3(0, 0.55f, distance - 1f), new Vector2(width - 2f, 1.1f), BoardTexture(random), new Vector2(width / 24f, 1f));
                boards.Add(board.GetComponent<Renderer>().material);
            }

            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    FloodLight(parent, new Vector3(x * 45f, 0, z * 53f));
        }

        float redTarget, blueTarget, red, blue, lastTime;

        /// <summary>응원석 반응. 1 환호, -1 좌절, 0 평소.</summary>
        public void React(float redFans, float blueFans)
        {
            redTarget = redFans;
            blueTarget = blueFans;
        }

        public void Animate(float time)
        {
            float step = Mathf.Clamp(time - lastTime, 0f, 0.1f) * 2.5f;
            lastTime = time;
            red = Mathf.MoveTowards(red, redTarget, step);
            blue = Mathf.MoveTowards(blue, blueTarget, step);
            Shader.SetGlobalFloat("_CheerRed", red);
            Shader.SetGlobalFloat("_CheerBlue", blue);
            for (int i = 0; i < boards.Count; i++)
                boards[i].mainTextureOffset = new Vector2(time * 0.05f, 0);
        }

        static void FloodLight(Transform parent, Vector3 at)
        {
            Shapes.Make(PrimitiveType.Cylinder, parent, at + Vector3.up * 13f, new Vector3(0.5f, 13f, 0.5f), new Color(0.3f, 0.3f, 0.34f));
            var head = new GameObject("Lamps").transform;
            head.SetParent(parent, false);
            head.localPosition = at + Vector3.up * 26.5f;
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
