using UnityEngine;

namespace Anseong.Skirmish
{
    // 시안의 출격 격납고와 v066 손 모델을 미리 합쳐 둔다. 런타임에는 본편 씬의 오브젝트를 복제하지 않는다.
    [PreferBinarySerialization]
    public sealed class PilotDockArt : ScriptableObject
    {
        public Mesh interior;
        public Mesh leftHand, leftArm, rightHand, rightArm;
        public Material mill, glove, guide;

        public bool Ready => interior && leftHand && leftArm && rightHand && rightArm &&
            mill && glove && guide && mill.shader.isSupported && glove.shader.isSupported && guide.shader.isSupported;
    }
}
