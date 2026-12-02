using System;

namespace EconomyMod.Core.Map
{
    // Quadratic B-spline voting and bounded domain warp, inspired by EmpireCraft Preview
    // d7923da SmoothBorders (2026-10-30). See docs/CITY_BORDER_REFERENCE_0412.md.
    // IDs, rather than object hashes or random state, keep the contour stable across saves.
    internal static class CityBorderGeometry
    {
        internal const int ZoneSize=8,Reach=2;
        private static readonly long[] candidates=new long[9];
        private static readonly float[] weights=new float[9];
        internal static long Sample(int x,int y,Func<int,int,long> zoneAt)
        {
            float px=x+3.6f*(Noise(x,y,101,13)*.6f+Noise(x,y,211,5)*.4f-.5f)*2;
            float py=y+3.6f*(Noise(x,y,307,13)*.6f+Noise(x,y,401,5)*.4f-.5f)*2;
            int zx=(int)Math.Floor(px/ZoneSize),zy=(int)Math.Floor(py/ZoneSize);
            float tx=(px+.5f)/ZoneSize-zx-.5f,ty=(py+.5f)/ZoneSize-zy-.5f;
            int count=0;
            for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++)
            {
                long owner=zoneAt(zx+dx,zy+dy);int index=0;
                while(index<count&&candidates[index]!=owner)index++;
                if(index==count){candidates[index]=owner;weights[index]=0;count++;}
                weights[index]+=Basis(dx,tx)*Basis(dy,ty);
            }
            long best=0;float score=float.MinValue;
            for(int i=0;i<count;i++)
            {
                long id=candidates[i];int seed=unchecked((int)id^(int)(id>>32));
                float current=weights[i]+.24f*(Noise(x,y,seed,10)*.6f+Noise(x,y,seed,4)*.4f-.5f);
                if(current>score||(current==score&&id<best)){best=id;score=current;}
            }
            return best;
        }
        private static float Basis(int offset,float t)=>offset<0?.5f*(.5f-t)*(.5f-t):offset>0?.5f*(.5f+t)*(.5f+t):.75f-t*t;
        private static float Noise(int x,int y,int seed,float scale)
        {
            float fx=x/scale,fy=y/scale;int ix=(int)Math.Floor(fx),iy=(int)Math.Floor(fy);
            float tx=fx-ix,ty=fy-iy;tx=tx*tx*(3-2*tx);ty=ty*ty*(3-2*ty);
            float a=Hash(ix,iy,seed),b=Hash(ix+1,iy,seed),c=Hash(ix,iy+1,seed),d=Hash(ix+1,iy+1,seed);
            return (a+(b-a)*tx)*(1-ty)+(c+(d-c)*tx)*ty;
        }
        private static float Hash(int x,int y,int seed)
        {
            unchecked{uint h=(uint)x*0x9E3779B9u^(uint)y*0x85EBCA6Bu^(uint)seed*0xC2B2AE35u;h^=h>>16;h*=0x7FEB352Du;h^=h>>15;h*=0x846CA68Bu;h^=h>>16;return (h&0xffffff)/16777215f;}
        }
    }
}
