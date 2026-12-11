using UnityEngine;

namespace BladeLab
{
    // All points are local to the grip. Two string segments meet at the moving nock.
    public sealed class BowStringRig : MonoBehaviour
    {
        public Transform TopTip, BottomTip, TopString, BottomString, NockedArrow;
        public Vector3 RestNock=new Vector3(0,0,-.12f);
        [Min(0)] public float DrawLength=.48f;
        public void Sample(float draw,bool loaded)
        {
            Vector3 nock=RestNock-Vector3.forward*(DrawLength*Mathf.Clamp01(draw));
            if(TopTip && TopString) Stretch(TopString,TopTip.localPosition,nock);
            if(BottomTip && BottomString) Stretch(BottomString,BottomTip.localPosition,nock);
            if(NockedArrow){ NockedArrow.localPosition=nock; NockedArrow.gameObject.SetActive(loaded); }
        }
        private static void Stretch(Transform part,Vector3 a,Vector3 b)
        {
            Vector3 d=b-a;
            part.localPosition=(a+b)*.5f;
            part.localRotation=Quaternion.FromToRotation(Vector3.up,d);
            var scale=part.localScale; scale.y=d.magnitude*.5f; part.localScale=scale;
        }
    }
}
