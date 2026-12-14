using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 맵의 어느 건물을 파괴 키트의 어느 판으로 바꾸는지와 부수는 세기. Resources/ArenaWreckageSet 하나를 <see cref="ArenaWreckage"/>가 읽는다.
    /// </summary>
    [CreateAssetMenu(menuName = "Anseong/Arena Wreckage Set", fileName = "ArenaWreckageSet")]
    public sealed class ArenaWreckageSet : ScriptableObject
    {
        [System.Serializable]
        public struct Site
        {
            [Tooltip("맵 장면에서 바꿀 건물(맨 위 물건)의 이름.")] public string mapName;
            [Tooltip("그 자리에 놓을 부서지는 판(Assets/MechIndustrial의 *_Destructible 프리팹).")] public GameObject prefab;
            [Tooltip("맵 건물에 대해 키트 판을 세로축으로 더 돌리는 각(0, 90, 180, 270). 확인 도구(Anseong/Wreckage/Check)가 두 모델의 높이 지도를 견줘 정해 적는다.")]
            public float yaw;
        }

        public Site[] sites = new Site[0];

        [Header("빗나간 포탄이 건물에 닿을 때")]
        [Min(0.5f), Tooltip("충격 반경(키트 크기 기준 m, 건물을 키운 배율만큼 커진다). 키트 시연의 마우스 클릭이 5.75, 옆 치기가 12.6.")] public float shellRadius = 10f;
        [Min(0.1f), Tooltip("충격 세기. 1이면 센 한 방, 약한 것도 쌓인다. 키트 시연의 클릭이 2.05.")] public float shellStrength = 2.4f;
        [Min(0f), Tooltip("포탄이 터진 자리에서 이 거리(m) 안에 건물 조각이 있으면 건물에 맞은 것으로 본다.")] public float shellTouch = 4f;

        [Header("보스·로봇의 판정 상자가 건물에 닿을 때(한 번 쓸 때마다)")]
        [Min(0f), Tooltip("대검, 로봇의 검.")] public float bladeStrength = 2.4f;
        [Min(0f), Tooltip("몸, 팔, 다리, 방패, 주먹.")] public float bodyStrength = 1.8f;
        [Min(0.01f), Tooltip("이보다 느리게 움직이는 상자는 부수지 않는다(m/s).")] public float contactSpeed = 3f;
    }
}
