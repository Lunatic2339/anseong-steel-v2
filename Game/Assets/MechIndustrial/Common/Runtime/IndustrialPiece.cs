using UnityEngine;

namespace MechIndustrial
{
    [DisallowMultipleComponent]
    public sealed class IndustrialPiece : MonoBehaviour
    {
        [HideInInspector] public IndustrialDestruction root;
        [HideInInspector] public int index, side;
        [HideInInspector] public bool anchor;
        [HideInInspector] public float area;
        [HideInInspector] public int[] links;
        [HideInInspector] public Vector3 home, boxSize;
        [HideInInspector] public MeshFilter surface;
        [HideInInspector] public MeshRenderer visual;
        [HideInInspector] public Mesh flat, buckled;
        [HideInInspector] public BoxCollider box;

        // Stages: bonded, failing (brief transfer delay), free, settled.
        [System.NonSerialized] internal int stage;
        [System.NonSerialized] internal float fatigue, timer;
        [System.NonSerialized] internal Rigidbody body;
        [System.NonSerialized] internal Vector3 launch, spin;
        [System.NonSerialized] internal bool landed;

        void OnCollisionEnter(Collision c)
        {
            if (!root || c.contactCount == 0) return;
            float speed = c.relativeVelocity.magnitude;
            if (stage == 2 && !landed && speed > 5f && timer > .14f)
            {
                landed = true;
                var hit = c.GetContact(0);
                root.Landing(hit.point, hit.normal, speed);
                return;
            }
            if (stage != 0 || !root.CanCollide(c, speed)) return;
            if (c.collider.TryGetComponent<IndustrialPiece>(out var other) && other.root == root) return;
            var point = c.GetContact(0);
            root.CollisionHit(point.point, point.normal, speed);
        }
    }
}
