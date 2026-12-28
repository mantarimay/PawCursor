#if PAW_RUST
using System;
using System.Runtime.InteropServices;

namespace Pocket
{
    internal static partial class Art
    {
        internal sealed partial class Body
        {
            [StructLayout(LayoutKind.Sequential)]
            struct VolumeParams
            {
                public const int Relight=1,Reindex=2;
                public int count,w,h,fw,fh,flags;
                public float cp,sp,cy,sy,mr,mc,row0,ry,cs,sn,floor;
            }

            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            unsafe delegate void ProjectVolume(Sample* src,Pigment* colors,uint* lit,float* ring,
                int* left,int* right,
                uint* dst,uint* tex,VolumeParams* args);

            static readonly ProjectVolume NativeProject=BindProjection();

            static unsafe ProjectVolume BindProjection()
            {
                // Use the same validated module as the cat renderer. Earlier
                // builds without this optional export keep using Project().
                IntPtr entry=Cat.PocketRasterEntry;
                if(entry==IntPtr.Zero || sizeof(Sample)!=32 || sizeof(Pigment)!=4 || sizeof(VolumeParams)!=68)return null;
                return Marshal.GetDelegateForFunctionPointer<ProjectVolume>(entry);
            }
        }
    }
}
#endif
