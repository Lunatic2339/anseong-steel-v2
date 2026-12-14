using UnityEngine;

namespace MechIndustrial
{
    /// <summary>Add to a foot or fist. Size and offset are local to the animated bone.
    /// No Rigidbody or trigger is required. Teleporting? Call Rebase after the move.</summary>
    [AddComponentMenu("Mech Industrial/Industrial Contact")]
    [DefaultExecutionOrder(200)]
    public sealed class IndustrialContact : MonoBehaviour
    {
        public Vector3 localCenter = new Vector3(0,.09f,0);
        public Vector3 localSize = new Vector3(1,.24f,1.65f);
        public LayerMask buildingLayers = ~0;
        [Min(.01f)] public float minimumSpeed = 2.5f;
        [Min(.01f)] public float strength = 2.15f;
        [Tooltip("A foot only crushes while descending. Disable for a hand or shoulder.")]
        public bool descendingOnly = true;

        /// <summary>Once per sweep that directly detached one or more pieces.</summary>
        public event System.Action Crushed;

        readonly Collider[] hits = new Collider[512];
        readonly IndustrialDestruction[] seen = new IndustrialDestruction[64];
        Vector3 previous;
        Quaternion previousRotation;

        void OnEnable() => Rebase();
        public void Rebase()
        {
            previous = transform.TransformPoint(localCenter);
            previousRotation = transform.rotation;
        }

        void LateUpdate() => Sweep(Time.deltaTime);

        public void Sweep(float deltaTime)
        {
            var current=transform.TransformPoint(localCenter);
            var rot=transform.rotation;
            var travel=current-previous;
            int broken = 0;
            float speed=travel.magnitude/Mathf.Max(.0001f,deltaTime);
            if (deltaTime>0 && speed>=minimumSpeed &&
                (!descendingOnly || Vector3.Dot(travel,Vector3.down)>.15f*travel.magnitude))
            {
                // Subdivide turns and diagonal movement before conservatively sweeping the sole.
                int steps=Mathf.Clamp(Mathf.Max(Mathf.CeilToInt(travel.magnitude / 2.5f),
                             Mathf.CeilToInt(Quaternion.Angle(previousRotation,rot)/8f)),1,32);
                Vector3 scale=transform.lossyScale;
                Vector3 half=Vector3.Scale(new Vector3(Mathf.Abs(scale.x),Mathf.Abs(scale.y),
                                        Mathf.Abs(scale.z)),localSize)*.5f;
                for (int i=0;i<steps;i++)
                {
                    float t=(i+.5f)/steps;
                    var mid=Vector3.Lerp(previous,current,t);
                    var orientation=Quaternion.Slerp(previousRotation,rot,t);
                    var diff=Quaternion.Inverse(orientation)*travel*(.5f/steps);
                    var ext=half+new Vector3(Mathf.Abs(diff.x),Mathf.Abs(diff.y),Mathf.Abs(diff.z));
                    int count=Physics.OverlapBoxNonAlloc(mid,ext,hits,orientation,buildingLayers,QueryTriggerInteraction.Ignore);
                    int n=0;
                    for (int j=0;j<count && n<seen.Length;j++)
                    {
                        if (!hits[j].TryGetComponent<IndustrialPiece>(out var p) || p.stage!=0 || !p.root) continue;
                        int k=0;
                        while(k<n && seen[k]!=p.root) k++;
                        if (k<n) continue;
                        seen[n++]=p.root;
                        broken += p.root.Crush(mid,orientation,ext,travel,strength);
                    }
                }
            }
            previous=current;
            previousRotation=rot;
            if (broken > 0) Crushed?.Invoke();
        }

        void OnDrawGizmosSelected()
        {
            var old=Gizmos.matrix;
            Gizmos.matrix=transform.localToWorldMatrix;
            Gizmos.color=new Color(1,.58f,.14f,.85f);
            Gizmos.DrawWireCube(localCenter,localSize);
            Gizmos.matrix=old;
        }
    }
}
