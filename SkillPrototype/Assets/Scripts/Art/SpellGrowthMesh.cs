using UnityEngine;

namespace BladeLab
{
    // Sweep a tapered ring along the same path used by the contact solver. Transport the normal
    // from ring to ring, so near-vertical tangents never flip the cross section.
    internal sealed class SpellGrowthMesh
    {
        const int Sides=8,Steps=24;
        readonly Mesh mesh;
        readonly Vector3[] vertices;
        readonly Vector3[] normals;
        readonly int branches;
        float last=-1;

        public SpellGrowthMesh(Transform parent,Material surface,int branchCount)
        {
            branches=branchCount;
            int rings=Steps+1+branches*4;
            vertices=new Vector3[rings*Sides];normals=new Vector3[vertices.Length];
            var uv=new Vector2[vertices.Length];
            var indices=new int[(Steps+branches*3)*Sides*6];
            int at=0;
            for(int j=0;j<rings;j++)
            for(int i=0;i<Sides;i++)
            {
                int a=j*Sides+i,b=j*Sides+(i+1)%Sides;
                uv[a]=new Vector2(i/(float)Sides,j<=Steps?j/(float)Steps:(j-Steps-1)%4/3f);
                if(j==Steps || j>Steps && (j-Steps)%4==0)continue;
                indices[at++]=a;indices[at++]=b;indices[at++]=a+Sides;
                indices[at++]=b;indices[at++]=b+Sides;indices[at++]=a+Sides;
            }
            mesh=new Mesh{name="法术生长路径"};mesh.MarkDynamic();
            mesh.vertices=vertices;mesh.uv=uv;mesh.triangles=indices;
            parent.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            parent.gameObject.AddComponent<MeshRenderer>().sharedMaterial=surface;
        }

        Vector3 Ring(int ring,Vector3 center,Vector3 tangent,Vector3 axis,float radius)
        {
            if(tangent.sqrMagnitude<1e-9f)tangent=Vector3.up;
            tangent.Normalize();
            axis=Vector3.ProjectOnPlane(axis,tangent);
            if(axis.sqrMagnitude<1e-5f)axis=Vector3.Cross(tangent,Mathf.Abs(tangent.z)<.9f?Vector3.forward:Vector3.up);
            axis.Normalize();
            var side=Vector3.Cross(tangent,axis);
            for(int i=0;i<Sides;i++)
            {
                float angle=i*2*Mathf.PI/Sides;
                var normal=Mathf.Cos(angle)*axis+Mathf.Sin(angle)*side;
                int k=ring*Sides+i;
                vertices[k]=center+normal*radius;normals[k]=normal;
            }
            return axis;
        }

        public void Grow(SpellRoute route,float t,Vector3 point)
        {
            if(t==last)return;
            last=t;
            var start=route.From;
            Vector3 Path(float f)=>route.Recipe.Form==SpellForm.尖锥?(point-start)*f:route.At(Mathf.Clamp01(f)*t)-start;
            float width=route.Recipe.Thickness*.5f*Mathf.Clamp01(t*6);
            var normal=route.Facing*Vector3.right;
            for(int i=0;i<=Steps;i++)
            {
                float f=i/(float)Steps;
                normal=Ring(i,Path(f),Path(f+.01f)-Path(f-.01f),normal,width*(1-f*f)*Mathf.Lerp(1,.55f,f));
            }
            for(int i=0;i<branches;i++)
            {
                float anchor=.18f+.62f*(i+.5f)/branches;
                var basePoint=Path(anchor/Mathf.Max(.001f,t));
                float reach=Mathf.Clamp01((t-anchor)*5)*width*3.8f;
                var side=route.Facing*Quaternion.AngleAxis(i*137.5f,Vector3.up)*Vector3.right;
                for(int j=0;j<4;j++)
                {
                    float f=j/3f;
                    var offset=side*(f*(1.4f-f))+Vector3.up*(f*f*.72f);
                    Ring(Steps+1+i*4+j,basePoint+offset*reach,side*(1.4f-2*f)+Vector3.up*(1.44f*f),Vector3.forward,reach*.14f*(1-f));
                }
            }
            mesh.vertices=vertices;mesh.normals=normals;mesh.RecalculateBounds();
        }
        public void Dispose()=>ArenaArtParts.DestroyOwned(mesh);
    }
}
