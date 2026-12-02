using System.Collections.Generic;
using UnityEngine;

namespace RefereeGame.Game
{
    /// <summary>기본 도형으로 만든 로우폴리 선수. 에셋 없이 자세를 코드로 잡는다.</summary>
    public sealed class PlayerFigure
    {
        public readonly Transform Root;
        readonly Transform body, leftLeg, rightLeg, leftKnee, rightKnee, leftArm, rightArm, leftElbow, rightElbow;

        public readonly RunStyle Style;
        /// <summary>바닥에 내려간 정도(0~1). 일어나는 동작을 이어 그릴 때 쓴다.</summary>
        public float Down { get; private set; }
        public bool Sliding { get; private set; }
        readonly float variation;   // 같은 유형이라도 선수마다 ±6%

        static readonly Color[] Skins =
        {
            new Color(0.91f, 0.74f, 0.60f), new Color(0.76f, 0.55f, 0.40f), new Color(0.45f, 0.30f, 0.22f),
        };

        public PlayerFigure(Transform parent, Color shirt, Color shorts, int number)
        {
            Style = number % 2 == 0 ? RunStyle.Strider : RunStyle.Patter;
            variation = 1f + (number * 7 % 13 - 6) * 0.01f;
            Root = new GameObject("Player " + number).transform;
            Root.SetParent(parent, false);
            body = new GameObject("Body").transform;
            body.SetParent(Root, false);

            var skin = Skins[number % Skins.Length];
            var hair = number % 2 == 0 ? new Color(0.08f, 0.06f, 0.05f) : new Color(0.35f, 0.22f, 0.10f);
            Shapes.Make(PrimitiveType.Capsule, body, new Vector3(0, 1.19f, 0), new Vector3(0.46f, 0.34f, 0.28f), shirt);
            Shapes.Make(PrimitiveType.Cube, body, new Vector3(0, 0.9f, 0), new Vector3(0.40f, 0.2f, 0.25f), shorts);
            Shapes.Make(PrimitiveType.Cylinder, body, new Vector3(0, 1.52f, 0), new Vector3(0.11f, 0.05f, 0.11f), skin);
            Shapes.Make(PrimitiveType.Sphere, body, new Vector3(0, 1.69f, 0), new Vector3(0.26f, 0.29f, 0.27f), skin);
            Shapes.Make(PrimitiveType.Sphere, body, new Vector3(0, 1.76f, -0.025f), new Vector3(0.28f, 0.2f, 0.29f), hair);
            Digits.Make(body, number, new Vector3(0, 1.22f, -0.15f), shirt.grayscale > 0.5f ? Color.black : Color.white);

            leftLeg = Joint(body, new Vector3(-0.12f, 0.86f, 0), 0.43f, 0.17f, shorts);
            rightLeg = Joint(body, new Vector3(0.12f, 0.86f, 0), 0.43f, 0.17f, shorts);
            leftKnee = Joint(leftLeg, new Vector3(0, -0.42f, 0), 0.42f, 0.13f, shirt);   // 양말
            rightKnee = Joint(rightLeg, new Vector3(0, -0.42f, 0), 0.42f, 0.13f, shirt);
            var boot = new Color(0.95f, 0.85f, 0.1f);
            Shapes.Make(PrimitiveType.Cube, leftKnee, new Vector3(0, -0.42f, 0.06f), new Vector3(0.14f, 0.09f, 0.27f), boot);
            Shapes.Make(PrimitiveType.Cube, rightKnee, new Vector3(0, -0.42f, 0.06f), new Vector3(0.14f, 0.09f, 0.27f), boot);

            leftArm = Joint(body, new Vector3(-0.28f, 1.43f, 0), 0.31f, 0.12f, shirt);
            rightArm = Joint(body, new Vector3(0.28f, 1.43f, 0), 0.31f, 0.12f, shirt);
            leftElbow = Joint(leftArm, new Vector3(0, -0.3f, 0), 0.32f, 0.09f, skin);
            rightElbow = Joint(rightArm, new Vector3(0, -0.3f, 0), 0.32f, 0.09f, skin);
        }

        // 관절 위치에 빈 객체를 두고 그 아래에 마디를 달아 회전시킨다.
        static Transform Joint(Transform parent, Vector3 at, float length, float width, Color color)
        {
            var pivot = new GameObject("Joint").transform;
            pivot.SetParent(parent, false);
            pivot.localPosition = at;
            Shapes.Make(PrimitiveType.Capsule, pivot, new Vector3(0, -length / 2f, 0), new Vector3(width, length / 2f + 0.02f, width), color);
            return pivot;
        }

        public void Place(Vector3 position, Vector3 facing)
        {
            Root.localPosition = position;
            facing.y = 0;
            if (facing.sqrMagnitude > 0.001f) Root.localRotation = Quaternion.LookRotation(facing);
        }

        public void Reset()
        {
            Down = 0;
            Sliding = false;
            body.localPosition = Vector3.zero;
            body.localRotation = Quaternion.identity;
            leftLeg.localRotation = rightLeg.localRotation = Quaternion.identity;
            leftKnee.localRotation = rightKnee.localRotation = Quaternion.identity;
            leftArm.localRotation = rightArm.localRotation = Quaternion.identity;
            leftElbow.localRotation = rightElbow.localRotation = Quaternion.identity;
        }

        /// <summary>
        /// 달리기 자세. 다리 주기를 시간이 아니라 이동 거리에 맞춰 발 미끄러짐을 줄인다.
        /// speed는 이 구간의 대표 속도이며, 느릴수록 보폭과 동작을 함께 줄인다.
        /// </summary>
        public void Run(float distance, float speed)
        {
            var s = Style;
            float effort = Mathf.Clamp(Mathf.Sqrt(speed / RunStyle.SprintSpeed), 0.55f, 1f);
            float step = s.StepLength * variation * effort;
            // 반 주기 = 한 걸음
            float phase = Mathf.PI * distance / step;
            float wave = Mathf.Sin(phase);
            float turn = Mathf.Cos(phase);
            float amount = effort * variation;

            float lean = s.Lean * amount;
            body.localRotation = Quaternion.Euler(lean, wave * s.Twist * amount, 0);
            body.localPosition = new Vector3(0, wave * wave * s.Bounce * amount, 0);

            // 다리는 몸통의 자식이라 상체 기울기를 빼 준다. 음수가 앞쪽.
            leftLeg.localRotation = Quaternion.Euler(Hip(wave, s.KneeLift * amount) - lean, 0, 0);
            rightLeg.localRotation = Quaternion.Euler(Hip(-wave, s.KneeLift * amount) - lean, 0, 0);
            // 다리를 앞으로 가져오는 동안 뒤꿈치를 접어 올린다.
            float heel = s.HeelKick * amount;
            leftKnee.localRotation = Quaternion.Euler(12f + Mathf.Max(0, turn) * (heel - 12f), 0, 0);
            rightKnee.localRotation = Quaternion.Euler(12f + Mathf.Max(0, -turn) * (heel - 12f), 0, 0);

            // 팔은 같은 쪽 다리와 반대로 흔든다.
            leftArm.localRotation = Quaternion.Euler(wave * s.ArmSwing * amount, 0, -s.ArmSpread);
            rightArm.localRotation = Quaternion.Euler(-wave * s.ArmSwing * amount, 0, s.ArmSpread);
            leftElbow.localRotation = rightElbow.localRotation = Quaternion.Euler(-s.Elbow * amount, 0, 0);
        }

        // swing 1이면 다리가 가장 앞, -1이면 가장 뒤. 뒤로는 덜 뻗는다.
        static float Hip(float swing, float lift)
        {
            return swing > 0 ? -swing * lift : -swing * lift * 0.55f;
        }

        /// <summary>슬라이딩 태클. amount 0→1.</summary>
        public void Tackle(float amount)
        {
            Down = amount;
            Sliding = true;
            body.localPosition = new Vector3(0, -0.55f * amount, 0);
            body.localRotation = Quaternion.Euler(-35f * amount, 0, 0);
            rightLeg.localRotation = Quaternion.Euler(-55f * amount, 0, 0);
            rightKnee.localRotation = Quaternion.identity;
            leftLeg.localRotation = Quaternion.Euler(-10f * amount, 0, 0);
            leftKnee.localRotation = Quaternion.Euler(110f * amount, 0, 0);
            leftArm.localRotation = Quaternion.Euler(50f * amount, 0, -30f * amount);
        }

        /// <summary>앞으로 넘어짐. flail이 true면 두 팔을 과장해서 든다.</summary>
        public void Fall(float amount, bool flail)
        {
            Down = amount;
            Sliding = false;
            body.localRotation = Quaternion.Euler(85f * amount, 0, 0);
            body.localPosition = new Vector3(0, 0.12f * amount, 0);
            float arms = flail ? -170f : -80f;
            leftArm.localRotation = Quaternion.Euler(arms * amount, 0, flail ? -25f : 0);
            rightArm.localRotation = Quaternion.Euler(arms * amount, 0, flail ? 25f : 0);
            leftElbow.localRotation = rightElbow.localRotation = Quaternion.Euler(-20f * amount, 0, 0);
            leftKnee.localRotation = Quaternion.Euler((flail ? 95f : 30f) * amount, 0, 0);
            rightKnee.localRotation = Quaternion.Euler((flail ? 70f : 15f) * amount, 0, 0);
        }

        /// <summary>골키퍼 다이빙. side 1은 자기 오른쪽, -1은 왼쪽. amount 0→1 동안 몸을 눕히며 뛰어오른다.</summary>
        public void Dive(float amount, float side)
        {
            float jump = Mathf.Sin(amount * Mathf.PI * 0.75f);
            body.localRotation = Quaternion.Euler(0, 0, -side * 80f * amount);
            body.localPosition = new Vector3(0, 0.75f * jump, 0);
            leftArm.localRotation = Quaternion.Euler(0, 0, -170f * amount);
            rightArm.localRotation = Quaternion.Euler(0, 0, 170f * amount);
            leftElbow.localRotation = rightElbow.localRotation = Quaternion.identity;
            // 차고 오른 뒤 반대쪽 다리가 접힌다.
            (side > 0 ? leftKnee : rightKnee).localRotation = Quaternion.Euler(60f * amount, 0, 0);
        }

        public void ArmOut(float amount)
        {
            rightArm.localRotation = Quaternion.Euler(0, 0, 88f * amount);
            rightElbow.localRotation = Quaternion.identity;
        }

        public void Protest(float time)
        {
            float wave = Mathf.Sin(time * 8f) * 15f;
            leftArm.localRotation = Quaternion.Euler(-30f + wave, 0, -35f);
            rightArm.localRotation = Quaternion.Euler(-30f - wave, 0, 35f);
            leftElbow.localRotation = rightElbow.localRotation = Quaternion.Euler(-75f, 0, 0);
        }
    }

    /// <summary>등번호. 글꼴 대신 막대 7개로 숫자를 만들어 다른 물체에 올바르게 가려진다.</summary>
    static class Digits
    {
        // 위, 오른쪽위, 오른쪽아래, 아래, 왼쪽아래, 왼쪽위, 가운데
        static readonly string[] Segments = { "1111110", "0110000", "1101101", "1111001", "0110011", "1011011", "1011111", "1110000", "1111111", "1111011" };

        public static void Make(Transform parent, int number, Vector3 center, Color color)
        {
            string text = number.ToString();
            for (int i = 0; i < text.Length; i++)
            {
                float x = center.x + (i - (text.Length - 1) / 2f) * 0.11f;
                var on = Segments[text[i] - '0'];
                Vector3[] at = { new Vector3(0, 0.08f), new Vector3(0.035f, 0.04f), new Vector3(0.035f, -0.04f), new Vector3(0, -0.08f), new Vector3(-0.035f, -0.04f), new Vector3(-0.035f, 0.04f), Vector3.zero };
                for (int s = 0; s < 7; s++)
                {
                    if (on[s] != '1') continue;
                    bool flat = s == 0 || s == 3 || s == 6;
                    Shapes.Make(PrimitiveType.Cube, parent, new Vector3(x, center.y, center.z) + at[s],
                        flat ? new Vector3(0.085f, 0.022f, 0.01f) : new Vector3(0.022f, 0.085f, 0.01f), color);
                }
            }
        }
    }

    public static class Shapes
    {
        static readonly Dictionary<Color, Material> Cache = new Dictionary<Color, Material>();

        public static Transform Make(PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;

            var renderer = go.GetComponent<Renderer>();
            Material material;
            // 같은 색은 재질을 공유해 개수를 줄인다.
            if (!Cache.TryGetValue(color, out material) || material == null)
            {
                material = new Material(renderer.sharedMaterial) { color = color };
                material.SetFloat("_Smoothness", 0.12f);   // 잔디와 천이 번들거리지 않게
                Cache[color] = material;
            }
            renderer.sharedMaterial = material;
            return go.transform;
        }
    }
}
