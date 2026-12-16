using System;
using UnityEngine;

namespace Anseong.Skirmish
{
    // Split the existing mesh in its own coordinates. The hilt continues to
    // follow the animated hand, while the tip leaves its hierarchy at impact.
    public sealed class FoundryFracture : IDisposable
    {
        public const float HiltLife = 1.18f;
        readonly Renderer source;
        readonly Transform hilt, tip;
        readonly Material stump, shard;
        readonly Mesh mesh;
        Vector3 center, offset, velocity, spin, axis;
        Quaternion initial, settled;
        float flight;
        bool active;

        public FoundryFracture(Renderer original, Shader fracture)
        {
            source = original;
            if (!original || !fracture || !original.TryGetComponent(out MeshFilter filter)) return;
            mesh = filter.sharedMesh;
            if (!mesh || !original.sharedMaterial) return;
            stump = new Material(original.sharedMaterial) { shader = fracture };
            shard = new Material(stump);
            stump.SetFloat("_Keep", -1f);
            shard.SetFloat("_Keep", 1f);
            hilt = Piece("Broken hilt", stump);
            tip = Piece("Detached tip", shard);
            hilt.SetParent(original.transform, false);
        }

        Transform Piece(string name, Material material)
        {
            var part = new GameObject(name) { layer = source.gameObject.layer };
            part.SetActive(false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = source.shadowCastingMode;
            renderer.receiveShadows = source.receiveShadows;
            return part.transform;
        }

        public void Break(Vector3 contact, Vector3 axis, Vector3 right)
        {
            if (!source || !tip || axis.sqrMagnitude < .001f) return;
            this.axis = axis = axis.normalized;
            var blade = source.transform;
            var local = blade.localToWorldMatrix;
            var bounds = mesh.bounds;
            var middle = local.MultiplyPoint3x4(bounds.center);
            // Project the fitted bounds along the grip axis. Keep a portion
            // above the hand even when the impact marker grazes the guard.
            var along = local.transpose.MultiplyVector(axis);
            var e = bounds.extents;
            float half = Mathf.Abs(along.x)*e.x + Mathf.Abs(along.y)*e.y + Mathf.Abs(along.z)*e.z;
            float station = Mathf.Clamp(Vector3.Dot(contact-middle,axis), -.27f*half, .18f*half);
            Vector3 cut = middle + axis*station;
            Vector3 across = Vector3.ProjectOnPlane(right, axis);
            if (across.sqrMagnitude < .01f) across = Vector3.ProjectOnPlane(Vector3.up, axis);
            Vector4 Plane(Vector3 normal)
            {
                var v = local.transpose.MultiplyVector(normal);
                return new Vector4(v.x, v.y, v.z, Vector3.Dot(blade.position-cut, normal));
            }
            foreach (var material in new[] { stump, shard })
            {
                material.SetVector("_Along", Plane(axis));
                material.SetVector("_Across", Plane(across.normalized));
            }

            initial = blade.rotation;
            tip.localScale = blade.lossyScale;
            center = cut + axis*((half-station)*.5f);
            offset = blade.position-center;
            var forward = Vector3.Cross(right, Vector3.up).normalized;
            velocity = right*7.2f + forward*6.8f + Vector3.up*1.4f + axis*1.7f;
            spin = (right + forward*.32f).normalized;
            const float gravity = 19f;
            float height = Mathf.Max(1f, center.y-blade.root.position.y-.46f);
            flight = (velocity.y + Mathf.Sqrt(velocity.y*velocity.y + 2f*gravity*height))/gravity;
            var landing = Spin(flight);
            var longAxis = landing*axis;
            var flat = Vector3.ProjectOnPlane(longAxis, Vector3.up);
            settled = Quaternion.FromToRotation(longAxis, flat.sqrMagnitude > .01f ? flat : forward) * landing;
            active = true;
            Show(0f);
        }

        Quaternion Spin(float t) => Quaternion.AngleAxis(157f*t, spin) * Quaternion.AngleAxis(95f*t, axis);

        // Absolute time makes playback independent of render cadence and scrubbing.
        public void Show(float age)
        {
            if (!active) return;
            age = Mathf.Max(0f,age);
            hilt.gameObject.SetActive(age < HiltLife);
            tip.gameObject.SetActive(age < 3.4f);
            float heat = Mathf.Exp(-age*4.8f);
            stump.SetFloat("_Heat",heat);
            shard.SetFloat("_Heat",heat);
            stump.SetFloat("_Loss",Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.71f,HiltLife,age)));
            shard.SetFloat("_Loss",Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(3.12f,3.4f,age)));
            float t = Mathf.Min(age,flight);
            float rest = age-t;
            var turn = Quaternion.Slerp(Spin(t), settled,
                Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(flight-.36f,flight,t)));
            float skid = .19f*(1f-Mathf.Exp(-rest*5f));
            float rebound = .58f*Mathf.Abs(Mathf.Sin(rest*13f))*Mathf.Exp(-rest*5f);
            var p = center+velocity*t+Vector3.down*(9.5f*t*t);
            p += Vector3.ProjectOnPlane(velocity,Vector3.up)*skid + Vector3.up*rebound;
            tip.SetPositionAndRotation(p+turn*offset, turn*initial);
        }

        public void Clear()
        {
            active = false;
            if (hilt) hilt.gameObject.SetActive(false);
            if (tip) tip.gameObject.SetActive(false);
        }

        public void Dispose()
        {
            Clear();
            if (hilt) Release(hilt.gameObject);
            if (tip) Release(tip.gameObject);
            Release(stump);
            Release(shard);
        }

        static void Release(UnityEngine.Object obj)
        {
            if (!obj) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }
    }
}
