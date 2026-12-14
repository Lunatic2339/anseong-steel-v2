using System;
using UnityEngine;

namespace MechIndustrial
{
    /// <summary>Pre-fractured static building. All hit API coordinates are world space.</summary>
    [DisallowMultipleComponent]
    public sealed class IndustrialDestruction : MonoBehaviour
    {
        [Header("Structure")]
        [Min(.05f)] public float toughness = 1f;
        [Min(1)] public float referenceArea = 38;
        [HideInInspector] public bool largeImpactRadius;
        [Range(0,6), Tooltip("Extra support links allowed after removing load-bearing plates.")]
        public int cantileverAllowance = 1;
        [Range(.05f,1)] public float criticalAnchorFraction = .36f;
        [Min(0)] public float cascadeTime = .48f;
        [Range(.1f,3)] public float debrisSpeed = .86f;
        [Range(12,256)] public int maxLiveBodies = 204;
        [Range(2,60)] public float settleDelay = 9;
        [Tooltip("Also respond to large external rigidbodies. Animated feet can use IndustrialContact directly.")]
        public LayerMask collisionMask = ~0;
        [Min(0)] public float minimumMass = 650;
        [Min(.1f)] public float minimumSpeed = 5;
        [HideInInspector] public IndustrialPiece[] pieces;
        [HideInInspector] public Renderer intact, slab;
        [HideInInspector] public ImpactFx fx;
        public int FailedCount { get; private set; }
        public int ActiveBodies { get; private set; }
        public int TotalCount => pieces.Length;
        public event Action<Vector3,float> Impacted;
        public event Action<int> PieceReleased;

        int[] distance, baseline, queue;
        int groundCount, pending;
        uint seed;
        float nextCollision, nextGround;
        bool split;

        void Awake()
        {
            if (pieces == null || pieces.Length == 0) { enabled = false; return; }
            queue = new int[pieces.Length];
            distance = new int[pieces.Length];
            baseline = new int[pieces.Length];
            groundCount = Trace(baseline);
            seed = 1701;
        }

        float Sample()
        {
            seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
            return (seed & 65535) / 65535f;
        }

        float Scale => Mathf.Max(.001f, Mathf.Abs(transform.lossyScale.x));
        float Resistance(IndustrialPiece p) =>
            toughness * (p.anchor ? 1.16f : p.side == 4 ? .81f : 1f) *
            Mathf.Clamp(Mathf.Sqrt(p.area / referenceArea),.81f,1.21f);

        // A value of one is a hard hit. Weak hits accumulate even when they do not detach a panel.
        public int Impact(Vector3 point, Vector3 direction, float radius, float strength = 1.55f)
        {
            if (!isActiveAndEnabled || radius <= 0 || strength <= 0) return 0;
            Vector3 axis = direction.sqrMagnitude < .0001f ? -transform.up : direction.normalized;
            int start = FailedCount;
            bool touched = false;
            float scale = Scale;
            Vector3 local = transform.InverseTransformPoint(point);
            foreach (var p in pieces)
            {
                if (p.stage != 0) continue;
                Vector3 offset = p.home - local;
                Vector3 v = offset + p.box.center;
                Vector3 h = p.boxSize * .5f;
                v = new Vector3(Mathf.Max(0,Mathf.Abs(v.x)-h.x), Mathf.Max(0,Mathf.Abs(v.y)-h.y),
                                Mathf.Max(0,Mathf.Abs(v.z)-h.z));
                float d = (v.magnitude*.82f + offset.magnitude*.18f) * scale / radius;
                if (d > 1f) continue;
                touched = true;
                float gain = strength * Mathf.Pow(1f-d*d,1.25f) / Resistance(p);
                p.fatigue += gain;
                if (p.fatigue >= 1) KnockOut(p,point,axis,gain,d*.088f);
            }
            if (touched) Report(point,-axis,radius,strength,start);
            return FailedCount-start;
        }

        /// <summary>Oriented swept volume of an animated contact. Half extents include the swept distance.</summary>
        public int Crush(Vector3 center, Quaternion orientation, Vector3 half, Vector3 direction, float strength = 2)
        {
            if (!isActiveAndEnabled || strength <= 0) return 0;
            int start = FailedCount;
            var inverse = Quaternion.Inverse(orientation);
            var axis = direction.sqrMagnitude < .0001f ? -transform.up : direction.normalized;
            var q = inverse * transform.rotation;
            Vector3 dx = Abs(q*Vector3.right), dy = Abs(q*Vector3.up), dz = Abs(q*Vector3.forward);
            Vector3 contact = Vector3.zero;
            int touches = 0;
            foreach (var p in pieces)
            {
                if (p.stage != 0) continue;
                Vector3 loc = transform.TransformPoint(p.home + p.box.center);
                Vector3 h = p.boxSize * (.5f*Scale);
                Vector3 r = half + h.x*dx + h.y*dy + h.z*dz;
                Vector3 delta = Abs(inverse * (loc-center));
                if (delta.x>r.x || delta.y>r.y || delta.z>r.z) continue;
                touches++;
                contact += loc;
                p.fatigue += strength / Resistance(p);
                if (p.fatigue >= 1) KnockOut(p,center,axis,strength,0);
            }
            if (touches > 0) Report(contact/touches,-axis,Mathf.Max(half.x,half.z)*.94f,strength,start);
            return FailedCount-start;
        }
        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x),Mathf.Abs(v.y),Mathf.Abs(v.z));

        void Report(Vector3 point, Vector3 normal, float radius, float strength, int start)
        {
            if (start != FailedCount) Propagate(point);
            float severity = Mathf.Clamp01(strength * (start==FailedCount ? .19f : .64f));
            if (fx) fx.Burst(point,normal,radius,severity,false);
            Impacted?.Invoke(point,severity);
        }

        void KnockOut(IndustrialPiece p, Vector3 hit, Vector3 axis, float gain, float delay)
        {
            var lateral = Vector3.ProjectOnPlane(transform.TransformPoint(p.home)-hit,axis).normalized;
            Vector3 launch = (axis*(4f+Sample()*4f) + lateral*(3f+Sample()*6f) +
                              transform.up*(1+Sample()*3.6f)) * Mathf.Clamp(gain,.6f,2.05f);
            Fail(p,delay,launch);
        }

        void Fail(IndustrialPiece p, float delay, Vector3 launch)
        {
            if (!split)
            {
                split = true;
                intact.enabled = false;
                slab.enabled = true;
                foreach (var part in pieces) part.visual.enabled = true;
            }
            p.stage = 1;
            p.launch = launch;
            p.spin = new Vector3(Sample()-.5f,Sample()-.5f,Sample()-.5f)*4.1f;
            p.timer = delay;
            p.box.enabled = false;
            pending++;
            FailedCount++;
        }

        // Shortest surviving paths from the foundation. Roof panels cannot support wall columns from above.
        int Trace(int[] steps)
        {
            int head=0, tail=0;
            for (int i=0;i<pieces.Length;i++)
            {
                steps[i] = int.MaxValue;
                if (!pieces[i].anchor || pieces[i].stage != 0) continue;
                queue[tail++] = i;
                steps[i] = 0;
            }
            int supports = tail;
            while (head<tail)
            {
                int i=queue[head++];
                var a=pieces[i];
                foreach (int j in a.links)
                {
                    var b=pieces[j];
                    if (b.stage != 0 || steps[j] != int.MaxValue || (a.side==4 && b.side!=4)) continue;
                    if (a.home.y - b.home.y > 2.3f) continue;
                    queue[tail++] = j;
                    steps[j] = steps[i]+1;
                }
            }
            return supports;
        }

        void Propagate(Vector3 source)
        {
            // Iterate to a fixed point so a newly unsupported island cannot hover.
            int previous;
            do
            {
                previous = FailedCount;
                int count = Trace(distance);
                bool collapse = count < groundCount*criticalAnchorFraction;
                for (int i=0;i<pieces.Length;i++)
                {
                    var p=pieces[i];
                    if (p.stage != 0 || p.anchor) continue;
                    int slack = p.side==4 ? cantileverAllowance+1 : cantileverAllowance;
                    if (!collapse && distance[i]!=int.MaxValue &&
                        (baseline[i]==int.MaxValue || distance[i]<=baseline[i]+slack)) continue;
                    float travel = Vector3.Distance(source,transform.TransformPoint(p.home))/Scale;
                    ReleaseByGravity(p, travel);
                }
            } while (previous != FailedCount);
        }

        void ReleaseByGravity(IndustrialPiece p, float travel)
        {
            Vector3 pull = transform.TransformDirection(new Vector3(-p.home.x,0,-p.home.z)).normalized;
            Fail(p,cascadeTime*(.1f + travel*.031f + Sample()*.31f),
                 pull*(.9f+Sample()*2.3f) - transform.up*(1f+Sample()*2.3f));
        }

        public void Collapse(Vector3 origin)
        {
            if (!isActiveAndEnabled) return;
            int start=FailedCount;
            foreach (var p in pieces)
                if (p.stage==0) ReleaseByGravity(p,Vector3.Distance(origin,transform.TransformPoint(p.home))/Scale);
            if (start!=FailedCount) Report(origin,transform.up,11*Scale,2,start);
        }

        void Release(IndustrialPiece p)
        {
            pending--; ActiveBodies++;
            p.stage=2;
            p.timer=0;
            p.surface.sharedMesh=p.buckled;
            p.box.size=p.boxSize*.75f;
            p.box.enabled=true;
            if (!p.body)
            {
                var b = p.gameObject.AddComponent<Rigidbody>();
                b.linearDamping=.12f;
                b.angularDamping=.48f;
                b.maxDepenetrationVelocity=4f;
                b.interpolation=RigidbodyInterpolation.Interpolate;
                b.solverIterations=7;
                p.body=b;
            }
            p.body.isKinematic=false;
            p.body.mass=Mathf.Clamp(p.area*4.6f*Scale*Scale,20,12000);
            p.body.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
            p.body.linearVelocity=p.launch*(debrisSpeed*Mathf.Sqrt(Scale));
            p.body.angularVelocity=p.spin;
            if (p.launch.sqrMagnitude<22 && fx)
                fx.Burst(p.transform.position,transform.up,3.6f*Scale,.65f,true);
            PieceReleased?.Invoke(p.index);
        }

        void FixedUpdate()
        {
            if (ActiveBodies==0 && pending==0) return;
            foreach (var p in pieces)
            {
                if (p.stage==1)
                {
                    p.timer -= Time.fixedDeltaTime;
                    if (p.timer<=0 && ActiveBodies<maxLiveBodies) Release(p);
                    continue;
                }
                if (p.stage!=2) continue;
                p.timer+=Time.fixedDeltaTime;
                if (p.timer<1.1f) continue;
                var b=p.body;
                bool quiet=b.IsSleeping() || (b.linearVelocity.sqrMagnitude<.08f && b.angularVelocity.sqrMagnitude<.05f);
                if ((!quiet && p.timer<settleDelay) ||
                    (p.timer<2.7f && !b.IsSleeping() && ActiveBodies<maxLiveBodies)) continue;
                b.isKinematic=true;
                p.stage=3;
                ActiveBodies--;
            }
        }

        internal bool CanCollide(Collision c,float speed)
        {
            return Time.time>=nextCollision && speed>=minimumSpeed && c.rigidbody &&
                   c.rigidbody.mass>=minimumMass && (collisionMask.value & (1<<c.gameObject.layer))!=0;
        }
        internal void CollisionHit(Vector3 point, Vector3 inward, float speed)
        {
            nextCollision=Time.time+.09f;
            Impact(point,inward,largeImpactRadius?Mathf.Clamp(speed*.44f,3,12):Mathf.Clamp(speed*.32f,2.6f,8.6f),Mathf.Clamp(speed*.15f,.65f,2.6f));
        }
        internal void Landing(Vector3 point,Vector3 normal,float speed)
        {
            if (Time.time<nextGround || !fx) return;
            nextGround=Time.time+.091f;
            fx.Burst(point,normal,Mathf.Clamp(speed*.26f,1.6f,7f),Mathf.Clamp01(speed*.054f),true);
        }

        public void Restore()
        {
            if (!isActiveAndEnabled) return;
            if (fx) fx.ClearFx();
            seed=1701;
            split=false;
            nextGround=nextCollision=0;
            ActiveBodies=FailedCount=pending=0;
            foreach (var p in pieces)
            {
                if (p.body) p.body.isKinematic=true;
                p.transform.SetLocalPositionAndRotation(p.home,Quaternion.identity);
                if (p.body)
                {
                    p.body.position=p.transform.position;
                    p.body.rotation=p.transform.rotation;
                }
                p.box.size=p.boxSize;
                p.box.enabled=true;
                p.visual.enabled=false;
                p.surface.sharedMesh=p.flat;
                p.stage=0; p.fatigue=p.timer=0; p.landed=false;
            }
            intact.enabled=true; slab.enabled=false;
            Physics.SyncTransforms();
        }
    }
}
