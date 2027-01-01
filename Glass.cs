using System.Windows.Media.Imaging;
using System.Windows.Media;
using V = System.Numerics.Vector3;

// Pre-render the optical layers once at 2x. Text and controls stay native WPF elements.
static class Glass
{
    static readonly Lazy<BitmapSource> Image=new(()=>Render(false));
    static readonly Lazy<BitmapSource> Night=new(()=>Render(true));
    public static BitmapSource For(bool dark)=>dark ? Night.Value : Image.Value;
    public static BitmapSource Surface => Image.Value;
    static float Sat(float x)=>Math.Clamp(x,0,1);
    static float Smooth(float x) { x=Sat(x); return x*x*(3-2*x); }
    static V Mix(V a,V b,float t)=>V.Lerp(a,b,Sat(t));
    // Broad silver reflections. Blur attenuates and widens the highlights behind glass.
    static V Paper(float x,float y,float blur)
    {
        float a=x/850, b=y/558;
        float light=.84f-.26f*a-.44f*b;
        float band=b+.55f*a-.15f*MathF.Sin(5.1f*a+1.9f)-.68f;
        float falloff=.012f+blur*.042f;
        float edge=1/(1+MathF.Abs(band)/falloff);
        light+=.50f*edge-.52f*Smooth(.5f+band/falloff)*Smooth(1-band/.26f);
        float reflection=a+.36f*b;
        light+=.22f*MathF.Cos(reflection*8-2.6f)+.08f*MathF.Sin(11*b+3*a);
        uint hash=unchecked((uint)((int)(x*2)*73856093 ^ (int)(y*2)*19349663));
        hash=unchecked((hash^(hash>>13))*1274126177u);
        float grain=((hash>>24)/255f-.5f)*(5f-3f*blur);
        return Mix(new(104,132,161),new(242,246,250),light)+new V(grain);
    }
    static float Distance(float x,float y,float w,float h,float r)
    {
        float u=MathF.Abs(x-w/2)-w/2+r,v=MathF.Abs(y-h/2)-h/2+r;
        return Math.Min(Math.Max(u,v),0)+MathF.Sqrt(Math.Max(0,u)*Math.Max(0,u)+Math.Max(0,v)*Math.Max(0,v))-r;
    }
    static BitmapSource Render(bool dark)
    {
        const int W=1700,H=1116;
        int[] pixels=new int[W*H];
        Parallel.For(0,H,j=>{
            float y=(j+.5f)*.5f;
            for(int i=0;i<W;i++)
            {
                float x=(i+.5f)*.5f;
                float outer=Distance(x,y,850,558,35);
                if(outer>0) continue;
                bool side=x<248;
                float px=x-(side?18:256), py=y-18, w=side?222:576;
                float D(float u,float v)=>Distance(u,v,w,522,27);
                float d=D(px,py);
                V c;
                float alpha;
                if(d>0)
                {
                    c=Paper(x,y,0);
                    float shadow=MathF.Exp(-MathF.Max(0,D(px-1,py-5))*.15f);
                    float rim=Smooth(outer+1.9f);
                    c*=1-.27f*shadow;
                    c=Mix(c,new(255),rim*.95f+.22f*MathF.Exp(outer*.5f));
                    alpha=.49f+.2f*shadow+.4f*rim;
                }
                else
                {
                    float nx=D(px+.5f,py)-D(px-.5f,py),ny=D(px,py+.5f)-D(px,py-.5f);
                    float lens=MathF.Exp(d*.14f);
                    float bend=49*lens;
                    float sx=x-nx*bend,sy=y-ny*bend;
                    c=Paper(sx,sy,1-lens);
                    c=Mix(c,new(250,252,255),(side?.45f:.65f)+.09f*(1-y/558)-.31f*lens);
                    float light=Sat(.52f-.45f*ny-.26f*nx);
                    float rim=Smooth(d+1.65f);
                    float bevel=MathF.Exp(-MathF.Abs(d+3.1f)*.62f);
                    float glint=Smooth(.5f+.5f*MathF.Cos(x*.016f+y*.009f));
                    c*=1-.22f*bevel*(1-light);
                    c=Mix(c,new(255),(.25f+.61f*light)*lens+rim*(.46f+.47f*glint));
                    // The caption at the foot of the sidebar needs a little more contrast.
                    float density=side ? .80f+.09f*Smooth((py-380)/95) : .87f;
                    alpha=density-.15f*lens+.32f*rim;
                }
                if (dark)
                {
                    float silver=Sat((c.Y-112)/140);
                    c=Mix(new(7,14,26),new(49,62,81),silver);
                    float rim=d<0 ? Smooth(d+1.6f) : Smooth(outer+1.9f);
                    float shine=.25f+.18f*MathF.Cos(x*.013f+y*.016f);
                    c=Mix(c,new(183,218,255),rim*shine);
                    if (d<0) alpha=.91f+.08f*rim;
                    else alpha=.69f+.2f*rim;
                }
                pixels[j*W+i]=((int)(255*Sat(alpha))<<24)|((int)c.X<<16)|((int)c.Y<<8)|(int)c.Z;
            }
        });
        var bmp=BitmapSource.Create(W,H,192,192,PixelFormats.Bgra32,null,pixels,W*4);
        bmp.Freeze();
        return bmp;
    }
}
