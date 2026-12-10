#if ANDROID_PORT
using System;
namespace MikuPlayerReplacer
{
    // Scalar math stays managed: Unity's generated Mathf wrapper invokes IL2CPP.
    internal static class AndroidMathf
    {
        public static float Abs(float x)=>Math.Abs(x);
        public static int Abs(int x)=>Math.Abs(x);
        public static float Min(float a,float b)=>a<b?a:b;
        public static int Min(int a,int b)=>a<b?a:b;
        public static float Max(float a,float b)=>a>b?a:b;
        public static int Max(int a,int b)=>a>b?a:b;
        public static float Max(params float[] a){if(a.Length==0)return 0;float r=a[0];for(int i=1;i<a.Length;i++)r=Max(r,a[i]);return r;}
        public static float Min(params float[] a){if(a.Length==0)return 0;float r=a[0];for(int i=1;i<a.Length;i++)r=Min(r,a[i]);return r;}
        public static float Clamp(float x,float a,float b){if(x<a)x=a;else if(x>b)x=b;return x;}
        public static int Clamp(int x,int a,int b){if(x<a)x=a;else if(x>b)x=b;return x;}
        public static float Clamp01(float x)=>Clamp(x,0,1);
        public static float Lerp(float a,float b,float t)=>a+(b-a)*Clamp01(t);
        public static float InverseLerp(float a,float b,float x)=>a!=b?Clamp01((x-a)/(b-a)):0;
        public static float SmoothStep(float a,float b,float t){t=Clamp01(t);return a+(b-a)*(t*t*(3-2*t));}
        public static float MoveTowards(float a,float b,float d)=>Abs(b-a)<=d?b:a+(b-a>=0?1:-1)*d;
        static float Repeat(float t,float len)=>Clamp(t-Floor(t/len)*len,0,len);
        public static float DeltaAngle(float a,float b){float d=Repeat(b-a,360);return d>180?d-360:d;}
        public static float LerpAngle(float a,float b,float t)=>a+DeltaAngle(a,b)*Clamp01(t);
        public static float Floor(float x)=>(float)Math.Floor(x);
        public static int FloorToInt(float x)=>(int)Math.Floor(x);
        public static int CeilToInt(float x)=>(int)Math.Ceiling(x);
        public static int RoundToInt(float x)=>(int)Math.Round(x,MidpointRounding.ToEven);
        public static float Sin(float x)=>(float)Math.Sin(x);
        public static float Cos(float x)=>(float)Math.Cos(x);
        public static float Tan(float x)=>(float)Math.Tan(x);
        public static float Acos(float x)=>(float)Math.Acos(x);
        public static float Asin(float x)=>(float)Math.Asin(x);
        public static float Atan2(float y,float x)=>(float)Math.Atan2(y,x);
        public static float Sqrt(float x)=>(float)Math.Sqrt(x);
        public static float Exp(float x)=>(float)Math.Exp(x);
        public static float Pow(float x,float y)=>(float)Math.Pow(x,y);
    }
}
#endif
