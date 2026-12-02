using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using NoWebGame.Diagnostics.Runtime.GameplayTrace;
using Object=UnityEngine.Object;
namespace ExitLab
{
    /// <summary>설정 조합별 실제 Play 진입/종료를 수행합니다. 사용자 씬에서는 실행하지 않습니다.</summary>
    [InitializeOnLoad]
    public static class GameplayTraceReloadChecks
    {
        private const string Key="TraceG5.Reload";
        private static string Output=>File.ReadAllText("g1-output-path.txt").Trim();
        private static string Result=>Path.Combine(Output,"reload-results.txt");
        private static void Check(bool ok,string label){if(!ok)throw new Exception(label);File.AppendAllText(Result,"PASS "+label+"\n");}
        static GameplayTraceReloadChecks()
        {
            EditorApplication.playModeStateChanged+=state=> {
                if(!SessionState.GetBool(Key,false))return;
                if(state==PlayModeStateChange.EnteredPlayMode)EditorApplication.delayCall+=InPlay;
                if(state==PlayModeStateChange.EnteredEditMode)EditorApplication.delayCall+=AfterPlay;
            };
        }
        public static void Run()
        {
            if(!Application.isBatchMode || !File.Exists("TargetMaskMigrationTestCopy.marker"))throw new Exception("Validation copy only");
            File.WriteAllText(Result,"");SessionState.SetBool(Key,true);SessionState.SetInt(Key+"Index",0);
            SessionState.SetBool(Key+"OldEnabled",EditorSettings.enterPlayModeOptionsEnabled);SessionState.SetInt(Key+"OldOptions",(int)EditorSettings.enterPlayModeOptions);
            Next();
        }
        private static void Next()
        {
            try
            {
                var index=SessionState.GetInt(Key+"Index",0);var combination=index/2;
                if(index>=8){Restore();EditorApplication.Exit(0);return;}
                if(index%2==0)
                {
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                    var settings=new GameObject("Reload settings").AddComponent<GameplayTraceSettings>();settings.traceEnabled=true;settings.categories=(TraceCategory)(-1);settings.sourceLabel="G5_Reload_"+combination;
                    EditorSceneManager.SaveScene(SceneManager.GetActiveScene(),"Assets/ExitLab/G5ValidationScene.unity");
                }
                EditorSettings.enterPlayModeOptionsEnabled=true;
                EditorSettings.enterPlayModeOptions=(combination%2==1?EnterPlayModeOptions.DisableDomainReload:0)|(combination>=2?EnterPlayModeOptions.DisableSceneReload:0);
                EditorApplication.EnterPlaymode();
            }
            catch(Exception e){Fail(e);}
        }
        private static void InPlay()
        {
            try
            {
                var index=SessionState.GetInt(Key+"Index",0);var prefix="cycle "+index+" ";
                var session=TraceRecorder.Current;Check(session!=null,prefix+"settings auto-start");
                Check(session.SessionId!=SessionState.GetString(Key+"Previous", ""),prefix+"session identity reset");
                Check(!session.Health().incomplete && string.IsNullOrEmpty(TraceRecorder.LastStartError),prefix+"clean writer and Everything config");
                var settings=Object.FindFirstObjectByType<GameplayTraceSettings>();Check(settings!=null,prefix+"settings present");
                var fields=BindingFlags.Instance|BindingFlags.NonPublic;
                typeof(GameplayTraceSettings).GetMethod("Update",fields).Invoke(settings,null);
                Check((string)typeof(GameplayTraceSettings).GetField("outputFile",fields).GetValue(settings)==session.FilePath,prefix+"Inspector output path");
                Check(((string)typeof(GameplayTraceSettings).GetField("recordingStatus",fields).GetValue(settings)).Contains("state"),prefix+"Inspector health");
                GameplayTraceSnapshot.Capture("ScenarioStarted","T13",index.ToString(),null);
                var token=new object();var id=session.Identity(token);Check(!string.IsNullOrEmpty(id),prefix+"fresh identity registry usable");
                session.ReleaseIdentity(token);Check(session.Identity(token)!=id,prefix+"explicit identity release does not reuse lifetime ID");
                var oldPath=session.FilePath;
                // A scene transition must not start a second writer or leak ownership of the old settings.
                Object.DestroyImmediate(settings.gameObject);
                var scene=SceneManager.CreateScene("G5 replacement "+index);var go=new GameObject("replacement settings");SceneManager.MoveGameObjectToScene(go,scene);
                settings=go.AddComponent<GameplayTraceSettings>();settings.traceEnabled=true;settings.categories=(TraceCategory)(-1);
                typeof(GameplayTraceSettings).GetMethod("Update",fields).Invoke(settings,null);
                Check(ReferenceEquals(session,TraceRecorder.Current) && session.FilePath==oldPath,prefix+"scene replacement retains one session");
                settings.enabled=false;settings.enabled=true;typeof(GameplayTraceSettings).GetMethod("Update",fields).Invoke(settings,null);
                Check(ReferenceEquals(session,TraceRecorder.Current),prefix+"settings disable enable retains session");
                GameplayTraceSnapshot.Capture("ScenarioEnded","T13",index.ToString(),null);
                SessionState.SetString(Key+"Path",session.FilePath);SessionState.SetString(Key+"Previous",session.SessionId);
                EditorApplication.ExitPlaymode();
            }
            catch(Exception e){Fail(e);}
        }
        private static void AfterPlay()
        {
            try
            {
                var path=SessionState.GetString(Key+"Path","");var rows=File.ReadAllLines(path).Select(JsonUtility.FromJson<TraceRecord>).ToArray();
                Check(rows[0].eventName=="SessionStarted" && rows.Last().eventName=="SessionEnded","actual Play exit closes file");
                Check(!rows.Last().health.incomplete,"reload footer complete");
                File.AppendAllText(Path.Combine(Output,"reload-files.txt"),path+"\n");
                SessionState.SetInt(Key+"Index",SessionState.GetInt(Key+"Index",0)+1);EditorApplication.delayCall+=Next;
            }
            catch(Exception e){Fail(e);}
        }
        private static void Restore()
        {
            SessionState.SetBool(Key,false);EditorSettings.enterPlayModeOptionsEnabled=SessionState.GetBool(Key+"OldEnabled",false);
            EditorSettings.enterPlayModeOptions=(EnterPlayModeOptions)SessionState.GetInt(Key+"OldOptions",0);
        }
        private static void Fail(Exception e){File.AppendAllText(Result,"FAIL "+e+"\n");Restore();Debug.LogException(e);EditorApplication.Exit(1);}
    }
}
