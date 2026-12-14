using System;
using System.Collections.Generic;
using Anseong.Pilot;
using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 부서지는 건물과 게임 사이의 창구. 부서지는 건물은 팀원의 파괴 키트(Assets/MechIndustrial)를 쓰는데, 키트는 이 어셈블리 밖에 있어서
    /// 게임 코드는 키트를 부르지 않고 여기만 본다. 키트와 잇는 쪽(Assets/_Anseong/Wreckage/ArenaWreckage)이 맵이 불리면 채운다.
    /// 맵이 없는 장면(회색 상자, 시험)에서는 비어 있고, 게임은 건물이 없는 것처럼 돈다.
    /// </summary>
    public static class ArenaWreck
    {
        /// <summary>빗나간 보스 포탄이 조준한 자리를 지나 부서지는 건물을 찾는 거리(m). 이 안에 건물이 없으면 전처럼 0.45초 지나 터진다.</summary>
        public const float ShellReach = 110f;

        /// <summary>from에서 direction(단위 벡터)으로 max 안에 부서지는 건물이 있으면 그 거리, 없으면 -1. 키트와 잇는 쪽이 채운다.</summary>
        public static Func<Vector3, Vector3, float, float> Ray;

        /// <summary>화면이 한 장을 그릴 때마다 상태와 이번에 일어난 일. 키트와 잇는 쪽이 듣고 건물을 부수거나 되돌린다.</summary>
        public static event Action<SkirmishState, IReadOnlyList<SkirmishEvent>> Presented;

        // 맵에서만 일어나는 접촉이다. 네트워크 전투 사건으로 다시 보내지 않는다.
        public static event Action<SkirmishMechArms, PilotSide> BuildingBroken;

        public static void ReportBreak(SkirmishMechArms robot, PilotSide arm) => BuildingBroken?.Invoke(robot, arm);

        public static float Distance(Vector3 from, Vector3 direction, float max) => Ray != null ? Ray(from, direction, max) : -1f;

        public static void Present(SkirmishState st, IReadOnlyList<SkirmishEvent> events) => Presented?.Invoke(st, events);
    }
}
