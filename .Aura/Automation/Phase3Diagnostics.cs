using System;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
public static class Phase3Diagnostics
{
    public static string Inspect()
    {
        var root=SceneManager.GetActiveScene().GetRootGameObjects().Single(g=>g.name=="LevelRoot");
        var player=root.transform.Find("Player");
        var components=player.GetComponents<Component>();
        var lines=new List<string>{ "Player pos="+player.position.ToString("R")+" rotation="+player.rotation.eulerAngles.ToString("R"), "spawn="+root.transform.Find("FutureGameplayMarkers/PlayerSpawn").position.ToString("R") };
        foreach(var c in components)
        {
            foreach(var p in c.GetType().GetProperties(BindingFlags.Public|BindingFlags.Instance).Where(p=>new[]{"CanControl","Move","Pitch","CursorCaptured","OwnedActionCount","IsGrounded","CurrentHealth","ShotsFired"}.Contains(p.Name)))
                lines.Add(c.GetType().Name+"."+p.Name+"="+p.GetValue(c));
        }
        return string.Join("\n",lines);
    }
    public static string CombatProbe()
    {
        string stage="start"; GameObject targetObject=null; var text=new List<string>();
        try
        {
            var root=SceneManager.GetActiveScene().GetRootGameObjects().Single(g=>g.name=="LevelRoot");
            var player=root.transform.Find("Player");
            var runtime=Assembly.Load("Assembly-CSharp"); var editor=Assembly.Load("Assembly-CSharp-Editor");
            var input=player.GetComponent(runtime.GetType("JuegoTI.Player.FpsInput"));
            var weapon=player.GetComponent(runtime.GetType("JuegoTI.Combat.HitscanWeapon"));
            foreach(var field in weapon.GetType().GetFields(BindingFlags.Instance|BindingFlags.NonPublic))
                if(field.FieldType.IsSubclassOf(typeof(UnityEngine.Object))) text.Add(field.Name+"="+(field.GetValue(weapon)??"NULL"));
            input.SendMessage("OnApplicationFocus",true); input.GetType().GetMethod("SetCursorCaptured").Invoke(input,new object[]{true});
            var camera=player.GetComponentInChildren<Camera>();
            stage="create target"; targetObject=new GameObject("Phase3_DIAGNOSTIC_ONLY_Target");
            var target=targetObject.AddComponent(editor.GetType("Phase3ValidationTarget")); text.Add("Target component="+(target==null?"NULL":target.GetType().FullName));
            stage="create collider"; var cube=GameObject.CreatePrimitive(PrimitiveType.Cube); cube.transform.SetParent(targetObject.transform,false); cube.layer=9;
            cube.transform.position=camera.transform.position+camera.transform.forward*4; cube.transform.localScale=new Vector3(.6f,.6f,.15f); Physics.SyncTransforms();
            stage="TryFire"; text.Add("Fired="+weapon.GetType().GetMethod("TryFire").Invoke(weapon,null));
            stage="target stats"; text.Add("Damage="+target.GetType().GetProperty("TotalDamage").GetValue(target));
            text.Add("Collider="+weapon.GetType().GetProperty("LastHitCollider").GetValue(weapon));
            return string.Join("\n",text);
        }
        catch(Exception e) { var error=e is TargetInvocationException ? e.InnerException : e; return stage+" FAILED: "+error+"\n"+string.Join("\n",text); }
        finally { if(targetObject!=null) UnityEngine.Object.DestroyImmediate(targetObject); }
    }
    public static string ArchiveResumeBackup()
    {
        const string path="Assets/Game/Editor/Phase3ResumeUnsavedBackup.unity";
        if(!System.IO.File.Exists(path)) return "Already archived.";
        System.IO.File.Copy(path,".Aura/Automation/Phase3ResumeUnsavedBackup.unity",true);
        AssetDatabase.DeleteAsset(path);
        return "Preserved resume backup outside Assets; no extra scene asset retained.";
    }
}
