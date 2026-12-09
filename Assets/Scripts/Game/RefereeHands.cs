using UnityEngine;

namespace RefereeGame.Game
{
    public enum Gesture { None, PointFoul, PlayOn, ArmUp, YellowCard, RedCard }

    /// <summary>1인칭 화면에 보이는 심판의 팔. 카메라의 자식이다.</summary>
    public sealed class RefereeHands
    {
        readonly Transform left, right, finger;
        readonly Transform yellow, red;
        float runAmount, runPhase;
        Gesture current;
        float started, lasts;

        public RefereeHands(Transform camera)
        {
            left = Arm(camera, "LeftHand");
            right = Arm(camera, "RightHand");
            var skin = new Color(0.82f, 0.62f, 0.48f);
            // 손가락은 앞쪽 위를 가리켜 손에 가려지지 않게 한다.
            var pointing = new Vector3(-0.45f, 0.55f, 0.7f).normalized;
            finger = Shapes.Make(PrimitiveType.Capsule, right, pointing * 0.075f, new Vector3(0.022f, 0.05f, 0.022f), skin);
            finger.localRotation = Quaternion.FromToRotation(Vector3.up, pointing);
            yellow = Shapes.Make(PrimitiveType.Cube, right, new Vector3(0, 0.085f, 0), new Vector3(0.075f, 0.11f, 0.006f), new Color(1f, 0.86f, 0f));
            red = Shapes.Make(PrimitiveType.Cube, right, new Vector3(0, 0.085f, 0), new Vector3(0.075f, 0.11f, 0.006f), new Color(0.9f, 0.05f, 0.05f));
            Show(Gesture.None);
        }

        // 원점이 손이고 팔뚝은 화면 아래 뒤쪽으로 뻗는다.
        static Transform Arm(Transform camera, string name)
        {
            var root = new GameObject(name).transform;
            root.SetParent(camera, false);
            var skin = new Color(0.82f, 0.62f, 0.48f);
            Shapes.Make(PrimitiveType.Sphere, root, Vector3.zero, new Vector3(0.065f, 0.075f, 0.065f), skin);
            // 팔은 화면 아래 바깥쪽에서 들어온다.
            float side = name == "RightHand" ? 1f : -1f;
            var toElbow = new Vector3(0.55f * side, -0.75f, -0.35f).normalized;
            Limb(root, toElbow, 0.02f, 0.13f, 0.045f, skin);
            Limb(root, toElbow, 0.13f, 0.52f, 0.07f, new Color(0.08f, 0.08f, 0.09f));   // 심판 유니폼 소매
            return root;
        }

        static void Limb(Transform parent, Vector3 direction, float from, float to, float width, Color color)
        {
            var part = Shapes.Make(PrimitiveType.Capsule, parent, direction * ((from + to) / 2f), new Vector3(width, (to - from) / 2f + 0.01f, width), color);
            part.localRotation = Quaternion.FromToRotation(Vector3.up, direction);
        }

        public void Show(Gesture gesture, float seconds = 2.2f)
        {
            current = gesture;
            started = Time.time;
            lasts = seconds;
            right.gameObject.SetActive(gesture != Gesture.None);
            left.gameObject.SetActive(gesture == Gesture.PlayOn);
            finger.gameObject.SetActive(gesture == Gesture.PointFoul || gesture == Gesture.ArmUp);
            yellow.gameObject.SetActive(gesture == Gesture.YellowCard);
            red.gameObject.SetActive(gesture == Gesture.RedCard);
        }

        /// <summary>뛰는 동안 화면 아래 양옆으로 팔이 번갈아 올라온다.</summary>
        public void Swing(float amount, float phase)
        {
            runAmount = amount;
            runPhase = phase;
        }

        public void Update()
        {
            if (current == Gesture.None)
            {
                bool running = runAmount > 0.25f;
                right.gameObject.SetActive(running);
                left.gameObject.SetActive(running);
                if (!running) return;
                float wave = Mathf.Sin(runPhase);
                right.localPosition = new Vector3(0.52f, -0.42f + Mathf.Max(0, wave) * 0.22f * runAmount, 0.6f + wave * 0.06f);
                left.localPosition = new Vector3(-0.52f, -0.42f + Mathf.Max(0, -wave) * 0.22f * runAmount, 0.6f - wave * 0.06f);
                return;
            }
            float age = Time.time - started;
            if (age > lasts)
            {
                Show(Gesture.None);
                return;
            }
            float raise = Mathf.SmoothStep(0, 1, age / 0.35f);
            Vector3 target;
            switch (current)
            {
                case Gesture.PointFoul: target = new Vector3(0.1f, -0.08f, 0.85f); break;
                case Gesture.ArmUp: target = new Vector3(0.18f, 0.22f, 0.8f); break;
                case Gesture.PlayOn: target = new Vector3(0.28f, -0.17f + Mathf.Sin(age * 9f) * 0.04f, 0.72f); break;
                default: target = new Vector3(0.16f, 0.1f, 0.75f); break;
            }
            var rest = new Vector3(0.35f, -0.6f, 0.55f);
            right.localPosition = Vector3.Lerp(rest, target, raise);
            left.localPosition = new Vector3(-right.localPosition.x, right.localPosition.y, right.localPosition.z);
        }
    }
}
