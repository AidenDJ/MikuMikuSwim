using System;
using System.Threading.Tasks;
namespace MikuPlayerReplacer
{
    internal static class MmsWorker
    {
        public static Task<T> Run<T>(Func<T> work)
        {
            return Task.Run(() =>
            {
#if ANDROID_PORT
                // Even Vector/Quaternion operators cross into IL2CPP in this port.
                // Attach only threads we own; never detach an existing attachment.
                var current = Il2CppInterop.Runtime.IL2CPP.il2cpp_thread_current();
                bool owned = current == IntPtr.Zero;
                if (owned) current = Il2CppInterop.Runtime.IL2CPP.il2cpp_thread_attach(
                    Il2CppInterop.Runtime.IL2CPP.il2cpp_domain_get());
                if (current == IntPtr.Zero) throw new InvalidOperationException("Cannot attach MMS worker to IL2CPP");
                try { return work(); }
                finally { if (owned) Il2CppInterop.Runtime.IL2CPP.il2cpp_thread_detach(current); }
#else
                return work();
#endif
            });
        }
    }
}
