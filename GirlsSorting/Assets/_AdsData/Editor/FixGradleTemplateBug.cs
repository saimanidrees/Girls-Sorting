using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Fix for https://issuetracker.unity3d.com/issues/android-template-variable-star-star-dir-unityproject-star-star-is-not-properly-substituted-when-exporting-a-gradle-project
/// This bug is fixed in Unity 2021.2.8. This script can be removed when updating Unity.
/// </summary>
class FixGradleTemplateBug : IPreprocessBuildWithReport, IPostprocessBuildWithReport
{
    public int callbackOrder { get { return 0; } }

    private const string GradleMainTemplatePath = "Assets/Plugins/Android/mainTemplate.gradle";

    private string originalMainTemplateContents = null;

    public void OnPreprocessBuild(BuildReport report)
    {
        originalMainTemplateContents = null;

        if (File.Exists(GradleMainTemplatePath))
        {
            originalMainTemplateContents = File.ReadAllText(GradleMainTemplatePath);
            string projectDir = Path.GetDirectoryName(Application.dataPath);
            Debug.Log($"To fix a bug, replacing **DIR_UNITYPROJECT** with \"{projectDir}\" in the gradle template file \"{GradleMainTemplatePath}\"."
                + " This fix can be removed after updating to Unity 2021.2.8 or later");
            string fixedContents = originalMainTemplateContents.Replace("**DIR_UNITYPROJECT**", projectDir);
            File.WriteAllText(GradleMainTemplatePath, fixedContents);
        }
    }

    public void OnPostprocessBuild(BuildReport report)
    {
        if (!string.IsNullOrEmpty(originalMainTemplateContents))
        {
            File.WriteAllText(GradleMainTemplatePath, originalMainTemplateContents);
            originalMainTemplateContents = null;
        }
    }
}