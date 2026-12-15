using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>외장 디테일을 추가하기 전의 스킨을 판정용으로 유지한다. 모델이 바뀌면 새 스킨을 따른다.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(SkinnedMeshRenderer))]
    public sealed class HitMeshSource : MonoBehaviour
    {
        [SerializeField] Mesh detailed;
        [SerializeField] Mesh original;

        public Mesh ForBody(Mesh current) =>
            current == detailed && original != null ? original : current;

#if UNITY_EDITOR
        public void Bind(Mesh visual, Mesh source)
        {
            detailed = visual;
            original = source;
        }
#endif
    }
}
