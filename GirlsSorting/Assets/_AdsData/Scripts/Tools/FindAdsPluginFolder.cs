using System.Collections;
using System.Collections.Generic;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;

public class FindAdsPluginFolder : MonoBehaviour {

	#if UNITY_EDITOR
    public Object[] Folders;

    int selectedFolder = -1;


    [ContextMenu("Next Folder")]
    public void NextFolder()
    {
        selectedFolder++;
        selectedFolder = selectedFolder % Folders.Length;

        Selection.activeObject = Folders[selectedFolder];
    }

    [ContextMenu("Select All")]
    public void SelectAll()
    {
        Selection.objects = Folders;
    }

     [ContextMenu("Delete All")]
    public void DeleteAll()
    {
        if (!EditorUtility.DisplayDialog("Delete Ads Plugin",
                $"This permanently deletes {Folders.Length} selected folder(s)/file(s) from the project. There is no undo.\n\nContinue?",
                "Delete", "Cancel"))
            return;

        Selection.objects = Folders;
        foreach (Object ob in Selection.objects)
        {
           string assetPath = AssetDatabase.GetAssetPath(ob);
           Debug.Log(assetPath);
           // DeleteAsset removes the matching .meta file as well, so no orphan metas are left behind.
           AssetDatabase.DeleteAsset(assetPath);
        }
        AssetDatabase.Refresh();
    }

 //   [MenuItem("Finz/Delete Ads Plugin")]
	//public static void DeletePlugin()
	//{
 //       Debug.Log("deleting stuff");
 //       foreach (Object ob in Selection.objects)
 //       {
 //             //  File.Delete;
 //          // DestroyImmediate((ob as Object),true);
 //          Debug.Log(AssetDatabase.GetAssetPath(ob));
 //          FileUtil.DeleteFileOrDirectory(AssetDatabase.GetAssetPath(ob));
 //          UnityEditor.AssetDatabase.Refresh();
 //       }
	//}

	#endif

}