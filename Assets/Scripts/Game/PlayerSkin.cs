using System.Collections.Generic;
using UnityEngine;

namespace RefereeGame.Game
{
    /// <summary>
    /// 사람 모양 선수 몸(MakeHuman, CC0). 자세는 PlayerFigure의 관절이 정하고,
    /// 여기서는 그 회전을 뼈대에 그대로 옮긴다. 애니메이션 파일이 필요 없다.
    /// </summary>
    sealed class PlayerSkin : MonoBehaviour
    {
        const float HeadBoneHeight = 1.64f;

        static readonly string[] Variants = { "a", "b", "c" };
        static readonly Color[] HairTints = { Color.white, new Color(0.45f, 0.4f, 0.38f), new Color(1f, 0.85f, 0.65f) };
        static readonly Dictionary<string, Material> Cache = new Dictionary<string, Material>();

        struct Link { public Transform bone, joint; public Quaternion rest; }

        readonly List<Link> links = new List<Link>();
        Transform root, body, hips;
        Vector3 hipRest;

        /// <summary>
        /// joints는 왼다리, 오른다리, 왼무릎, 오른무릎, 왼팔, 오른팔, 왼팔꿈치, 오른팔꿈치 순서다.
        /// </summary>
        public static void Attach(Transform root, Transform body, Transform chest, Transform headJoint, Transform[] joints, int number,
                                  Color shirt, Color shorts, float size)
        {
            string variant = Variants[number % Variants.Length];
            var model = Instantiate(Resources.Load<GameObject>("Players/" + variant), root, false);
            var skin = root.gameObject.AddComponent<PlayerSkin>();
            skin.root = root;
            skin.body = body;

            var bones = new Dictionary<string, Transform>();
            foreach (var t in model.GetComponentsInChildren<Transform>())
                bones[t.name.Substring(t.name.LastIndexOf(':') + 1)] = t;

            var head = root.InverseTransformPoint(bones["Head"].position);
            model.transform.localScale *= HeadBoneHeight * size / head.y;

            // 내려받은 자세(A자)를 관절의 기준 자세(팔다리가 아래로 곧게)에 맞춘다.
            foreach (var side in new[] { "Left", "Right" })
            {
                float x = side == "Left" ? -1 : 1;
                Point(root, bones[side + "Arm"], bones[side + "ForeArm"], new Vector3(x * 0.16f, -1, 0));
                Point(root, bones[side + "ForeArm"], bones[side + "Hand"], new Vector3(x * 0.08f, -1, 0));
                Point(root, bones[side + "UpLeg"], bones[side + "Leg"], new Vector3(x * 0.02f, -1, 0));
                Point(root, bones[side + "Leg"], bones[side + "Foot"], new Vector3(0, -1, 0));
            }

            skin.hips = bones["Hips"];
            skin.hipRest = root.InverseTransformPoint(skin.hips.position);
            // 부모 뼈부터 차례로 옮겨야 한다.
            string[] driven = { "Hips", "Spine1", "Head", "LeftUpLeg", "RightUpLeg", "LeftLeg", "RightLeg", "LeftArm", "RightArm", "LeftForeArm", "RightForeArm" };
            for (int i = 0; i < driven.Length; i++)
            {
                var bone = bones[driven[i]];
                skin.links.Add(new Link
                {
                    bone = bone,
                    joint = i == 0 ? body : i == 1 ? chest : i == 2 ? headJoint : joints[i - 3],
                    rest = Quaternion.Inverse(root.rotation) * bone.rotation,
                });
            }

            Dress(model, variant, number, shirt, shorts);
            PrintNumber(root, model, bones["Spine2"], number, size, shirt.grayscale > 0.5f ? Color.black : Color.white);
        }

        // 등번호는 상의 뒷면의 실제 표면에 붙이고 등뼈를 따라 움직이게 한다.
        static void PrintNumber(Transform root, GameObject model, Transform spine, int number, float size, Color color)
        {
            var back = new List<Vector3>();
            var baked = new Mesh();
            foreach (var renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                renderer.BakeMesh(baked, true);
                var vertices = baked.vertices;
                var toWorld = Matrix4x4.TRS(renderer.transform.position, renderer.transform.rotation, Vector3.one);
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length && i < baked.subMeshCount; i++)
                {
                    var name = materials[i].name;
                    if (!name.StartsWith("Kit") || name.StartsWith("KitShorts")) continue;
                    foreach (var index in baked.GetTriangles(i))
                        back.Add(root.InverseTransformPoint(toWorld.MultiplyPoint3x4(vertices[index])));
                }
            }
            Object.Destroy(baked);
            Digits.Make(root, spine, number, new Vector3(0, 1.29f * size, 0), color, back);
        }

        static void Point(Transform root, Transform bone, Transform child, Vector3 direction)
        {
            var from = child.position - bone.position;
            var to = root.TransformDirection(direction.normalized);
            bone.rotation = Quaternion.FromToRotation(from, to) * bone.rotation;
        }

        static void Dress(GameObject model, string variant, int number, Color shirt, Color shorts)
        {
            foreach (var renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                renderer.updateWhenOffscreen = true;   // 넘어지거나 몸을 날려도 사라지지 않게
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    var source = materials[i];
                    var name = source.name;
                    if (name.StartsWith("KitShorts")) materials[i] = Cloth(source, shorts);
                    else if (name.StartsWith("Kit")) materials[i] = Cloth(source, shirt);
                    else
                    {
                        var key = name.Substring(name.LastIndexOf('.') + 1);
                        bool hair = key.StartsWith("short");
                        var tint = hair ? HairTints[number / 3 % HairTints.Length] : Color.white;
                        materials[i] = Textured(source, variant + "_" + key, tint, hair || key.StartsWith("eyebrow"));
                    }
                }
                renderer.sharedMaterials = materials;
            }
        }

        static Material Cloth(Material source, Color color)
        {
            string key = "cloth " + ColorUtility.ToHtmlStringRGB(color);
            Material material;
            if (Cache.TryGetValue(key, out material) && material != null) return material;
            material = new Material(source) { color = color };
            material.SetFloat("_Smoothness", 0.18f);
            return Cache[key] = material;
        }

        // FBX에는 텍스처가 연결되어 있지 않아 이름으로 붙인다.
        static Material Textured(Material source, string texture, Color tint, bool cutout)
        {
            string key = texture + " " + ColorUtility.ToHtmlStringRGB(tint);
            Material material;
            if (Cache.TryGetValue(key, out material) && material != null) return material;

            material = new Material(source) { mainTexture = Resources.Load<Texture2D>("Players/" + texture), color = tint };
            material.SetFloat("_Smoothness", 0.15f);
            material.SetFloat("_Surface", 0);
            material.SetOverrideTag("RenderType", "Opaque");
            material.SetInt("_SrcBlend", 1);
            material.SetInt("_DstBlend", 0);
            material.SetInt("_ZWrite", 1);
            material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = 2000;
            if (cutout)
            {
                material.SetFloat("_AlphaClip", 1);
                material.SetFloat("_Cutoff", 0.4f);
                material.EnableKeyword("_ALPHATEST_ON");
                material.renderQueue = 2450;
            }
            return Cache[key] = material;
        }

        // 자세는 Update에서 정해지므로 그 뒤에 옮긴다.
        void LateUpdate()
        {
            hips.position = body.TransformPoint(hipRest);
            foreach (var link in links) link.bone.rotation = link.joint.rotation * link.rest;
        }
    }
}
