using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RefereeGame.Game
{
    /// <summary>
    /// 2층 계단식 관중석 한 면. 계단과 사람을 메시 하나로 합쳐 그린다.
    /// 지역 좌표에서 +z가 뒤쪽이고 관중은 -z(경기장)를 본다.
    /// </summary>
    public sealed class CrowdStand
    {
        const float Seat = 0.62f, RowDepth = 0.8f;
        const float Body = 0, Hand = 1, Flag = 2, Head = 3, Structure = 4;

        public const int LowerRows = 13, UpperRows = 10;
        public const float Top = 15.4f, Depth = 21f;

        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Color32> colors = new List<Color32>();
        readonly List<Vector2> info = new List<Vector2>();
        readonly List<Vector2> move = new List<Vector2>();
        readonly List<int> triangles = new List<int>();
        readonly System.Random random;

        static readonly Color Concrete = new Color(0.30f, 0.31f, 0.34f);
        static readonly Color RedFan = new Color(0.82f, 0.11f, 0.12f), BlueFan = new Color(0.12f, 0.27f, 0.82f);
        static readonly Color[] Clothes =
        {
            new Color(0.12f, 0.12f, 0.14f), new Color(0.22f, 0.24f, 0.30f), new Color(0.72f, 0.72f, 0.70f),
            new Color(0.35f, 0.27f, 0.20f), new Color(0.20f, 0.30f, 0.22f), new Color(0.50f, 0.50f, 0.55f),
        };
        static readonly Color[] Skins = { new Color(0.86f, 0.68f, 0.55f), new Color(0.72f, 0.52f, 0.39f), new Color(0.45f, 0.31f, 0.23f) };
        static readonly Color[] Hairs = { new Color(0.08f, 0.06f, 0.05f), new Color(0.30f, 0.20f, 0.11f), new Color(0.55f, 0.45f, 0.25f), new Color(0.5f, 0.5f, 0.5f) };

        CrowdStand(int seed) { random = new System.Random(seed); }

        /// <summary>teamAt은 지역 x 좌표의 좌석이 어느 팀 응원석인지 알려 준다(0 홍룡, 1 청해).</summary>
        public static void Build(Transform parent, float front, float width, System.Func<float, int> teamAt, int seed)
        {
            var stand = new CrowdStand(seed);
            stand.Tier(front, width, 1.3f, LowerRows, 0.45f, teamAt);
            float upperFront = front + LowerRows * RowDepth + 1.6f;
            stand.Tier(upperFront, width, 9.4f, UpperRows, 0.6f, teamAt);
            // 1·2층 사이의 벽과 난간, 맨 뒤 벽
            stand.Box(new Vector3(0, 8.15f, upperFront - 0.15f), new Vector3(width, 2.3f, 0.2f), Concrete * 0.55f);
            stand.Box(new Vector3(0, 10.15f, upperFront - 0.3f), new Vector3(width, 0.08f, 0.08f), Concrete * 2f);
            stand.Box(new Vector3(0, 9.5f, front + Depth), new Vector3(width, 19f, 0.3f), Concrete * 0.35f);
            stand.Create(parent);
        }

        void Tier(float front, float width, float baseHeight, int rows, float rise, System.Func<float, int> teamAt)
        {
            int seats = Mathf.FloorToInt(width / Seat);
            for (int row = 0; row < rows; row++)
            {
                float z = front + row * RowDepth, y = baseHeight + row * rise;
                // 앞면과 바닥
                Quad(new Vector3(-width / 2, y - rise, z), new Vector3(width, 0, 0), new Vector3(0, rise, 0), Vector3.back, Concrete * 0.8f);
                Quad(new Vector3(-width / 2, y, z), new Vector3(width, 0, 0), new Vector3(0, 0, RowDepth), Vector3.up, Concrete);

                for (int i = 0; i < seats; i++)
                {
                    float x = -width / 2 + (i + 0.5f) * Seat;
                    if (i % 17 >= 15) continue;                 // 통로
                    if (random.Next(100) < 7) continue;         // 빈자리
                    Person(new Vector3(x + Range(-0.06f, 0.06f), y, z + 0.4f + Range(-0.08f, 0.08f)), teamAt(x));
                }
            }
            // 맨 앞 난간
            Box(new Vector3(0, baseHeight + 0.35f, front - 0.1f), new Vector3(width, 0.07f, 0.07f), Concrete * 2f);
        }

        void Person(Vector3 at, int team)
        {
            float phase = (float)random.NextDouble();
            float size = Range(0.9f, 1.1f);
            var fan = team == 0 ? RedFan : BlueFan;
            var shirt = random.Next(100) < 62 ? fan : Clothes[random.Next(Clothes.Length)];
            shirt *= Range(0.7f, 1.1f);
            var skin = Skins[random.Next(Skins.Length)];
            var hair = Hairs[random.Next(Hairs.Length)];

            // 어깨가 넓고 허리가 좁은 몸통
            Trapezoid(at + new Vector3(0, 0.12f, 0), 0.34f * size, 0.48f * size, 0.52f * size, shirt, phase, Body, team);
            // 어깨선 위의 좁은 윗면
            float shoulder = 0.12f + 0.52f * size;
            Trapezoid(at + new Vector3(0, shoulder, 0), 0.48f * size, 0.16f * size, 0.08f * size, shirt * 0.85f, phase, Body, team);
            // 머리: 팔각형 얼굴과 머리카락
            var head = at + new Vector3(0, shoulder + 0.2f * size, -0.01f);
            Disc(head, 0.13f * size, 0.15f * size, skin, phase, Head, team);
            Disc(head + new Vector3(0, 0.07f * size, -0.012f), 0.14f * size, 0.095f * size, hair, phase, Head, team);

            // 팔: 평소에는 몸 옆, 환호할 때 손끝이 올라간다.
            for (int side = -1; side <= 1; side += 2)
            {
                var top = at + new Vector3(side * 0.23f * size, shoulder - 0.03f, -0.02f);
                var hand = at + new Vector3(side * 0.3f * size, 0.18f, -0.1f);
                Arm(top, hand, 0.085f * size, shirt * 0.9f, skin, phase, team);
            }

            // 깃발과 머플러
            if (random.Next(1000) < 9)
            {
                Piece(at + new Vector3(0.25f, 0.4f, -0.05f), new Vector3(0.035f, 1.3f, 0), Concrete * 2f, phase, Body, team, 1);
                var corner = at + new Vector3(0.27f, 1.15f, -0.06f);
                Piece(corner, new Vector3(0.8f, 0.27f, 0), fan, phase, Flag, team, 1);
                Piece(corner + new Vector3(0, 0.27f, 0), new Vector3(0.8f, 0.27f, 0), Color.white * 0.85f, phase, Flag, team, 1);
            }
            else if (random.Next(100) < 8)
                Piece(at + new Vector3(-0.25f, shoulder - 0.1f, -0.14f), new Vector3(0.5f, 0.09f, 0), fan * 1.15f, phase, Body, team, 1);
        }

        float Range(float from, float to) { return from + (float)random.NextDouble() * (to - from); }

        void Vertex(Vector3 position, Vector3 normal, Color color, float phase, float kind, float moving, int team)
        {
            color.a = 1;
            vertices.Add(position);
            normals.Add(normal);
            colors.Add(color);
            info.Add(new Vector2(phase, kind));
            move.Add(new Vector2(moving, team));
        }

        void Join(int first, int count)
        {
            for (int i = 1; i < count - 1; i++)
            {
                triangles.Add(first);
                triangles.Add(first + i);
                triangles.Add(first + i + 1);
            }
        }

        void Quad(Vector3 corner, Vector3 across, Vector3 along, Vector3 normal, Color color)
        {
            int first = vertices.Count;
            foreach (var p in new[] { corner, corner + along, corner + along + across, corner + across })
                Vertex(p, normal, color, 0, Structure, 0, 0);
            Join(first, 4);
        }

        void Box(Vector3 center, Vector3 size, Color color)
        {
            var low = center - size / 2;
            Quad(low, new Vector3(size.x, 0, 0), new Vector3(0, size.y, 0), Vector3.back, color);
            Quad(low + new Vector3(0, size.y, 0), new Vector3(size.x, 0, 0), new Vector3(0, 0, size.z), Vector3.up, color);
        }

        // 몸통은 둥글어 보이도록 양옆 법선을 바깥으로 기울인다.
        void Trapezoid(Vector3 bottom, float lowWidth, float highWidth, float height, Color color, float phase, float kind, int team)
        {
            int first = vertices.Count;
            var left = new Vector3(-0.7f, 0.3f, -0.65f).normalized;
            var right = new Vector3(0.7f, 0.3f, -0.65f).normalized;
            Vertex(bottom + new Vector3(-lowWidth / 2, 0, 0), left, color * 0.75f, phase, kind, 1, team);
            Vertex(bottom + new Vector3(-highWidth / 2, height, 0), left, color, phase, kind, 1, team);
            Vertex(bottom + new Vector3(highWidth / 2, height, 0), right, color, phase, kind, 1, team);
            Vertex(bottom + new Vector3(lowWidth / 2, 0, 0), right, color * 0.75f, phase, kind, 1, team);
            Join(first, 4);
        }

        void Disc(Vector3 center, float halfWidth, float halfHeight, Color color, float phase, float kind, int team)
        {
            int first = vertices.Count;
            for (int i = 0; i < 8; i++)
            {
                float a = -i * Mathf.PI / 4;
                var edge = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                var normal = new Vector3(edge.x * 0.6f, edge.y * 0.6f, -0.55f).normalized;
                Vertex(center + new Vector3(edge.x * halfWidth, edge.y * halfHeight, 0), normal, color, phase, kind, 1, team);
            }
            Join(first, 8);
        }

        void Arm(Vector3 shoulder, Vector3 hand, float width, Color sleeve, Color skin, float phase, int team)
        {
            var half = new Vector3(width / 2, 0, 0);
            var normal = new Vector3(0, 0.3f, -0.95f);
            int first = vertices.Count;
            Vertex(shoulder - half, normal, sleeve, phase, Body, 1, team);
            Vertex(shoulder + half, normal, sleeve, phase, Body, 1, team);
            Vertex(hand + half * 0.8f, normal, skin, phase, Hand, 1, team);
            Vertex(hand - half * 0.8f, normal, skin, phase, Hand, 1, team);
            Join(first, 4);
        }

        void Piece(Vector3 corner, Vector3 size, Color color, float phase, float kind, int team, float moving)
        {
            int first = vertices.Count;
            Vertex(corner, Vector3.back, color, phase, kind, moving, team);
            Vertex(corner + new Vector3(0, size.y, 0), Vector3.back, color, phase, kind, moving, team);
            Vertex(corner + new Vector3(size.x, size.y, 0), Vector3.back, color, phase, kind, moving, team);
            Vertex(corner + new Vector3(size.x, 0, 0), Vector3.back, color, phase, kind, moving, team);
            Join(first, 4);
        }

        void Create(Transform parent)
        {
            var mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetUVs(0, info);
            mesh.SetUVs(1, move);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();

            var go = new GameObject("Crowd");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = new Material(Resources.Load<Shader>("Crowd/Crowd"));
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }
    }
}
