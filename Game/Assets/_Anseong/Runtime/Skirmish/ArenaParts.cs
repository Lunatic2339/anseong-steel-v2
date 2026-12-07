using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 맵에서 게임이 쓰는 것들을 찾는 창구. 맵 장면(Steelworks35m_Showcase)의 "SC_Arena"에 붙어 있다.
    /// 맵은 겹쳐 불러오므로 <see cref="Current"/>는 맵이 다 불린 뒤(SkirmishMapLoader.Loaded)에 쓴다. 없으면 null이다(회색 상자 장면 등).
    /// 여기 있는 물건은 전부 충돌체가 없다. 판정과 움직임은 게임이 한다.
    /// </summary>
    [ExecuteAlways]
    public class ArenaParts : MonoBehaviour
    {
        public static ArenaParts Current { get; private set; }

        [Header("출격")]
        [Tooltip("격납고 안에서 로봇이 서서 시작하는 자리와 보는 방향(발밑).")] public Transform robotStart;
        [Tooltip("격납고 문 한가운데의 땅. 여기를 지나면 밖이다.")] public Transform hangarDoor;
        public ArenaShutter shutter;

        [Header("보스가 쓰는 것")]
        [Tooltip("배관 다리에 얹힌, 뜯어 던질 파이프. 축은 물건의 z, 가운데가 원점. 뜯으면 게임이 옮긴다(자리는 빈 채로 남는다).")] public Transform[] pipes = new Transform[0];
        [Tooltip("벽돌 건물 앞 잔해의 쇳덩이. 원점은 덩어리의 가운데.")] public Transform[] chunks = new Transform[0];
        [Tooltip("통로 남쪽의 크레인. Fallen 0~1.")] public ArenaToppler crane;
        [Tooltip("대검이 가른 땅 자국의 본. 꺼져 있고, PlaceScar가 복사해 놓는다.")] public GameObject scarTemplate;

        void OnEnable() { Current = this; }
        void OnDisable() { if (Current == this) Current = null; }

        /// <summary>대검이 가른 땅 자국 하나를 놓는다. along은 칼이 지나간 방향(수평), length는 길이(본은 20).</summary>
        public GameObject PlaceScar(Vector3 ground, Vector3 along, float length = 20f)
        {
            if (scarTemplate == null) return null;
            along.y = 0f;
            if (along.sqrMagnitude < 0.0001f) along = Vector3.forward;
            var scar = Instantiate(scarTemplate, new Vector3(ground.x, 0f, ground.z), Quaternion.LookRotation(along.normalized, Vector3.up), transform);
            scar.name = "Sword scar";
            scar.transform.localScale = new Vector3(1f, 1f, length / 20f);
            scar.SetActive(true);
            return scar;
        }
    }
}
