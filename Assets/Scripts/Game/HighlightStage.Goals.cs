using System.Collections.Generic;
using UnityEngine;

namespace RefereeGame.Game
{
    /// <summary>골망과, 페널티 지역 장면의 골키퍼.</summary>
    public sealed partial class HighlightStage
    {
        const float GoalHalf = 3.66f, GoalHeight = 2.44f, NetTopDepth = 0.9f, NetBottomDepth = 1.7f, NetCell = 0.3f;

        // 장면마다 달라지는 구도. 장면을 부르기 전에 Vary로 정하고, 그 장면이 끝날 때까지(다시 보기 포함) 그대로다.
        float mirror = 1f;        // 득점·페널티 장면의 좌우 (-1이면 거울상)
        float shotHeight = 1.1f;  // 슛이 골망에 닿는 높이
        float shotWide = 2f;      // 골문 가운데에서 슛이 닿는 곳까지의 거리
        float eyeBack = 0f;       // 심판이 서는 자리의 거리 차이 (-1.5~1.5)
        float outFlip = 1f;       // 아웃 장면의 앞뒤 (터치라인 장면만)
        float outZoom = 40f;      // 아웃 장면에서 당겨 볼 때의 화각

        public void Vary(int number)
        {
            var random = new System.Random(number);
            mirror = random.Next(2) == 0 ? 1f : -1f;
            shotHeight = new[] { 0.45f, 0.8f, 1.1f, 1.75f }[random.Next(4)];
            shotWide = 1.6f + (float)random.NextDouble() * 1.3f;
            eyeBack = ((float)random.NextDouble() * 2f - 1f) * 1.5f;
            outFlip = random.Next(2) == 0 ? 1f : -1f;
            outZoom = 34f + (float)random.NextDouble() * 12f;
        }

        PlayerFigure sceneKeeper;   // goalArea의 자식이라 페널티 지역 장면에서만 보인다
        Material netMaterial;

        /// <summary>선 격자로 만든 골망. 공이 닿은 곳이 뒤로 밀렸다가 흔들리며 가라앉는다.</summary>
        sealed class GoalNet
        {
            readonly Mesh mesh;
            readonly Vector3 centre, back;
            readonly Vector3[] rest, moved;
            bool bulged;

            public GoalNet(Mesh mesh, Vector3 centre, Vector3 back)
            {
                this.mesh = mesh;
                this.centre = centre;
                this.back = back;
                rest = mesh.vertices;
                moved = (Vector3[])rest.Clone();
                mesh.MarkDynamic();
            }

            // since는 공이 닿은 뒤 지난 시간. 음수면 가만히 있는 모양이다. 시간만으로 정해져 다시 보기에서도 같다.
            public void Ripple(Vector3 impact, float since)
            {
                if (since < 0)
                {
                    if (bulged) mesh.vertices = rest;
                    bulged = false;
                    return;
                }
                // 출렁임은 잦아들고, 공 무게만큼의 처짐만 남는다.
                float swing = 0.55f * Mathf.Exp(-2.2f * since) * Mathf.Sin(11f * since) + 0.12f * Mathf.Clamp01(since / 0.1f);
                for (int i = 0; i < rest.Length; i++)
                {
                    var point = rest[i];
                    // 골대에 묶인 앞쪽 가장자리는 움직이지 않는다.
                    float free = Mathf.Clamp01(Vector3.Dot(point - centre, back) / 0.6f);
                    float near = Mathf.Exp(-(point - impact).sqrMagnitude / 1.4f);
                    moved[i] = point + back * (swing * free * near);
                }
                mesh.vertices = moved;
                mesh.RecalculateBounds();
                bulged = true;
            }
        }

        // centre: 골라인 가운데, along: 골대 폭 방향, back: 골 뒤쪽. 뒷면·윗면·양옆을 선 격자 하나로 그린다.
        GoalNet Net(Transform parent, Vector3 centre, Vector3 along, Vector3 back)
        {
            var points = new List<Vector3>();
            Vector3 left = centre - along * GoalHalf, right = centre + along * GoalHalf;
            Vector3 up = Vector3.up * GoalHeight, top = back * NetTopDepth, bottom = back * NetBottomDepth;

            Grid(points, left + bottom, right + bottom, left + up + top, right + up + top);   // 뒷면
            Grid(points, left + up, right + up, left + up + top, right + up + top);           // 윗면
            Grid(points, left, left + bottom, left + up, left + up + top);                    // 왼쪽
            Grid(points, right, right + bottom, right + up, right + up + top);                // 오른쪽

            var indices = new int[points.Count];
            for (int i = 0; i < indices.Length; i++) indices[i] = i;
            var mesh = new Mesh();
            mesh.SetVertices(points);
            mesh.SetIndices(indices, MeshTopology.Lines, 0);

            if (netMaterial == null)
                netMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = new Color(0.65f, 0.67f, 0.7f) };
            var net = new GameObject("Net");
            net.transform.SetParent(parent, false);
            net.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = net.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = netMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return new GoalNet(mesh, centre, back);
        }

        // 네 모서리 a-b(한쪽 변), c-d(맞은편 변) 사이를 격자로 채운다.
        static void Grid(List<Vector3> points, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int across = Mathf.Max(1, Mathf.RoundToInt(Mathf.Max((b - a).magnitude, (d - c).magnitude) / NetCell));
            int down = Mathf.Max(1, Mathf.RoundToInt(Mathf.Max((c - a).magnitude, (d - b).magnitude) / NetCell));
            // 휘어질 수 있도록 줄 하나를 칸마다 끊어서 넣는다.
            System.Func<int, int, Vector3> knot = (i, j) =>
                Vector3.Lerp(Vector3.Lerp(a, b, (float)i / across), Vector3.Lerp(c, d, (float)i / across), (float)j / down);
            for (int i = 0; i <= across; i++)
                for (int j = 0; j <= down; j++)
                {
                    if (j < down) { points.Add(knot(i, j)); points.Add(knot(i, j + 1)); }
                    if (i < across) { points.Add(knot(i, j)); points.Add(knot(i + 1, j)); }
                }
        }

        // 골키퍼는 사건 지점보다 골문 쪽에 있어 어느 심판 위치에서도 접촉을 가리지 않는다.
        void PoseSceneKeeper(float t)
        {
            if (!goalArea.gameObject.activeSelf) return;
            var ballAt = ball.localPosition;
            var at = new Vector3(Mathf.Clamp(ballAt.x * 0.3f, -2.5f, 2.5f), 0, 9.8f);
            var facing = ballAt - at;
            sceneKeeper.Reset();
            sceneKeeper.Place(at, facing);
            sceneKeeper.Set(t);
        }
    }
}