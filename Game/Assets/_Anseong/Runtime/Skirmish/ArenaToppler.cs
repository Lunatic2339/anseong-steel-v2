using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 쓰러지는 구조물(크레인). 게임은 <see cref="Fallen"/> 하나만 바꾼다(0 서 있음, 1 다 쓰러져 땅에 누움).
    /// 이 물건은 쓰러질 때 땅에 남는 발끝(회전축)에 놓여 있고, 값에 따라 그 축으로 눕는다.
    /// 시간에 따라 값을 어떻게 올릴지는 게임이 정한다(처음엔 천천히, 끝에 빨라지게 올리면 무게가 산다).
    /// </summary>
    [ExecuteAlways]
    public class ArenaToppler : MonoBehaviour
    {
        [SerializeField, Range(0f, 1f)] float fallen;
        [SerializeField, Tooltip("다 쓰러졌을 때의 회전(서 있을 때 기준, 이 물건의 축으로).")] Vector3 fallenEuler = new Vector3(88f, 0f, 0f);
        [SerializeField, Tooltip("서 있을 때의 회전(부모 기준).")] Quaternion standing = Quaternion.identity;
        [SerializeField, Tooltip("쓰러진 뒤 땅을 차지하는 자리(세계 좌표 X·Z의 가운데와 크기). 길이 얼마나 좁아지는지 게임이 알 수 있게.")] Rect fallenFootprint;
        [SerializeField, Tooltip("서 있을 때만 켜 두는 것(서 있는 모습의 그림자 등).")] GameObject[] onlyStanding = new GameObject[0];

        /// <summary>0 서 있음, 1 다 쓰러짐.</summary>
        public float Fallen
        {
            get => fallen;
            set { fallen = Mathf.Clamp01(value); Apply(); }
        }

        /// <summary>쓰러진 뒤 땅을 차지하는 자리. x·y는 세계 좌표의 X·Z 최솟값.</summary>
        public Rect FallenFootprint => fallenFootprint;

        public void Bind(Quaternion standingRotation, Vector3 fallenAngles, Rect footprint, GameObject[] standingOnly)
        {
            standing = standingRotation; fallenEuler = fallenAngles; fallenFootprint = footprint; onlyStanding = standingOnly;
            Apply();
        }

        void OnEnable() { Apply(); }
        void OnValidate() { if (isActiveAndEnabled) Apply(); }

        void Apply()
        {
            transform.localRotation = standing * Quaternion.Euler(fallenEuler * fallen);
            foreach (var thing in onlyStanding) if (thing != null) thing.SetActive(fallen < 0.02f);
        }
    }
}
