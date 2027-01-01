using System.Windows.Media.Imaging;
using System.Windows.Media;
using V = System.Numerics.Vector3;

// Pre-render the optical layers once at 2x. Text and controls stay native WPF elements.
static class Glass
{
    static readonly Lazy<BitmapSource> Image=new(Render);
    public static BitmapSource Surface => Image.Value;
    static float Sat(float x)=>Math.Clamp(x,0,1);
    static float Smooth(float x) { x=Sat(x); return x*x*(3-2*x); }
    static V Mix(V a,V b,float t)=>V.Lerp(a,b,Sat(t));
    // A soft silver matte with a low-contrast, stationary grain.
    static V Paper(float x,float y,float blur)
    {
        float a=x/850, b=y/558;
        float light=Sat(.86f-.27f*a-.51f*b+.08f*MathF.Cos(a*4+b*2));
        uint hash=unchecked((uint)((int)(x*2)*73856093 ^ (int)(y*2)*19349663));
        hash=unchecked((hash^(hash>>13))*1274126177u);
        float grain=((hash>>24)/255f-.5f)*(blur>8?1.5f:6f);
        return Mix(new(153,164,177),new(235,239,243),light)+new V(grain);
    }
    static float Distance(float x,float y,float w,float h,float r)
    {
        float u=MathF.Abs(x-w/2)-w/2+r,v=MathF.Abs(y-h/2)-h/2+r;
        return Math.Min(Math.Max(u,v),0)+MathF.Sqrt(Math.Max(0,u)*Math.Max(0,u)+Math.Max(0,v)*Math.Max(0,v))-r;
    }
    static BitmapSource Render()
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
                if(d>0)
                {
                    c=Paper(x,y,0);
                    c*=1-.20f*MathF.Exp(-MathF.Max(0,D(px,py-5))*.17f);
                    if(outer>-1.2f) c=Mix(c,new(255),.8f);
                }
                else
                {
                    float nx=D(px+.5f,py)-D(px-.5f,py),ny=D(px,py+.5f)-D(px,py-.5f);
                    float lens=MathF.Exp(d*.16f);
                    float bend=34*lens;
                    float sx=x-nx*bend,sy=y-ny*bend;
                    c=Paper(sx,sy,62*(1-lens));
                    c=(c+Paper(sx,sy-23,60)+Paper(sx,sy+23,60))/3;
                    c=Mix(c,new(250,251,252),(side?.38f:.73f)+.10f*(1-y/558)-.24f*lens);
                    float light=.6f-.3f*ny-.15f*nx;
                    c=Mix(c,new(255),light*lens*.62f+Smooth(d+1.8f)*.78f);
                    if(d< -1.5f) c*=1-.065f*lens;
                }
                pixels[j*W+i]=unchecked((int)0xff000000)|((int)c.X<<16)|((int)c.Y<<8)|(int)c.Z;
            }
        });
        var bmp=BitmapSource.Create(W,H,192,192,PixelFormats.Bgra32,null,pixels,W*4);
        bmp.Freeze();
        return bmp;
    }
}
