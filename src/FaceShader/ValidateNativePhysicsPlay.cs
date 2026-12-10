using UnityEditor;using UnityEditor.SceneManagement;using UnityEngine.SceneManagement;
[InitializeOnLoad]public static class ValidateNativePhysicsPlay
{
 const string Pending="MMS.NativePhysicsValidation.Pending";
 static ValidateNativePhysicsPlay(){EditorApplication.playModeStateChanged+=Changed;}
 public static void Run(){SessionState.SetBool(Pending,true);EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);EditorApplication.isPlaying=true;}
 static void Changed(PlayModeStateChange state){if(state==PlayModeStateChange.EnteredPlayMode&&SessionState.GetBool(Pending,false)){SessionState.SetBool(Pending,false);if(System.Environment.GetEnvironmentVariable("MMS_PHYSICS_TOY")=="1")EditorApplication.delayCall+=ValidateNativeJointAxis.Run;else EditorApplication.delayCall+=ValidateHairRuntimeMotion.Run;}}
}
