using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Filament.EditorTools
{
    public static class WebBuild
    {
        const string Scene="Assets/Filament/Scenes/Studio.unity";
        const string Pipeline="Assets/Filament/Settings/FilamentURP.asset";
        const string Renderer="Assets/Filament/Settings/WebRenderer.asset";
        [MenuItem("Filament/Configure URP and Web")]
        public static void Configure()
        {
            var urp=AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(Pipeline);
            if(!urp)
            {
                var renderer=AssetDatabase.LoadAssetAtPath<UniversalRendererData>(Renderer);
                if(!renderer)
                {
                    renderer=ScriptableObject.CreateInstance<UniversalRendererData>();
                    renderer.name="WebRenderer";
                    AssetDatabase.CreateAsset(renderer,Renderer);
                }
                urp=UniversalRenderPipelineAsset.Create(renderer);
                urp.name="FilamentURP";
                AssetDatabase.CreateAsset(urp,Pipeline);
            }
            urp.msaaSampleCount=4;
            urp.supportsHDR=false;
            urp.supportsCameraDepthTexture=false;
            urp.supportsCameraOpaqueTexture=false;
            urp.renderScale=1f;
            urp.useSRPBatcher=false; // Per-leg pose arrays are updated per material.
            EditorUtility.SetDirty(urp);
            GraphicsSettings.defaultRenderPipeline=urp;
            int current=QualitySettings.GetQualityLevel();
            for(int i=0;i<QualitySettings.names.Length;i++)
            {
                QualitySettings.SetQualityLevel(i,false);
                QualitySettings.renderPipeline=urp;
            }
            QualitySettings.SetQualityLevel(current,false);
            EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene(Scene,true)};
            PlayerSettings.productName="Filament";
            PlayerSettings.companyName="Filament Studio";
            PlayerSettings.colorSpace=ColorSpace.Gamma;
            PlayerSettings.defaultWebScreenWidth=1440;
            PlayerSettings.defaultWebScreenHeight=960;
            PlayerSettings.runInBackground=false;
            PlayerSettings.WebGL.template="PROJECT:Filament";
            // Keep individual files below the Pages limit. Unity can inflate
            // .unityweb assets even on a plain static host without custom headers.
            PlayerSettings.WebGL.compressionFormat=WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback=true;
            PlayerSettings.WebGL.dataCaching=false;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.WebGL,false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL,new[]{GraphicsDeviceType.OpenGLES3});
            AssetDatabase.SaveAssets();
            if(GraphicsSettings.defaultRenderPipeline!=urp||QualitySettings.renderPipeline!=urp)
                throw new BuildFailedException("The selected pipeline must be URP.");
            Debug.Log("Filament ready: "+urp.name+" / "+EditorUserBuildSettings.activeBuildTarget);
        }

        [MenuItem("Filament/Build Web")]
        public static void Build()
        {
            if(!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL,BuildTarget.WebGL))
                throw new BuildFailedException("Install Web Build Support for this editor.");
            if(EditorUserBuildSettings.activeBuildTarget!=BuildTarget.WebGL)
                throw new BuildFailedException("Switch to Web in Build Profiles first, or use BuildWeb.command.");
            Configure();
            var folder=Environment.GetEnvironmentVariable("FILAMENT_WEB_OUTPUT");
            if(string.IsNullOrEmpty(folder))folder=Path.GetFullPath(Path.Combine(Application.dataPath,"..","..","Web"));
            foreach(string name in new[]{"Filament","Backdrop"})
            {
                var shader=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Filament/Resources/"+name+".shader");
                if(!shader||ShaderUtil.ShaderHasError(shader))throw new BuildFailedException(name+" shader import failed");
            }
            BuildReport report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{
                scenes=new[]{Scene},locationPathName=folder,target=BuildTarget.WebGL,options=BuildOptions.None
            });
            if(report.summary.result!=BuildResult.Succeeded||!File.Exists(Path.Combine(folder,"index.html")))
                throw new BuildFailedException("Filament Web build failed: "+report.summary.totalErrors+" errors.");
            Debug.Log($"Filament Web built to {folder} ({report.summary.totalSize} bytes).");
        }
    }
}
