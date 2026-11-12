using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class ValidateNativeRuntime
{
    private const string Key="MMS.NativeRuntimeTest";
    static ValidateNativeRuntime()
    {
        if(SessionState.GetBool(Key,false))EditorApplication.update+=StartWhenReady;
    }
    public static void Run()
    {
        SessionState.SetBool(Key,true);EditorApplication.update-=StartWhenReady;
        EditorApplication.update+=StartWhenReady;EditorApplication.isPlaying=true;
    }
    private static void StartWhenReady()
    {
        if(!Application.isPlaying)return;
        EditorApplication.update-=StartWhenReady;SessionState.SetBool(Key,false);
        Debug.Log("NATIVE_RUNTIME_ASYNC_TEST_START");ValidateNativeBridge.Run();
    }
}
