// ============================================================================
// TestAlleeEtroite.cs  (script d'éditeur : n'est pas compilé dans le jeu)
// Rôle    : outil de test de « Demander le passage » (Adapter les PNJ au visiteur).
//           Menu TP > Test : allée étroite -> crée l'objet Test_AlleeEtroite :
//           une cloison qui barre le hall en z = 7,2 avec un seul passage de
//           1,6 m (x 24,4 -> 26,0). Un visiteur immobile dans ce passage bouche
//           le seul chemin : Bloque passe à vrai et l'opérateur demande le passage.
// Utilisation : hors Play, les objets restent dans la scène (annulable par Ctrl+Z).
//           Activer Test_AlleeEtroite pour tester, le désactiver sinon.
//           En Play, les objets disparaissent à l'arrêt.
// Séance  : TP3 — Adapter les PNJ au visiteur (test du sujet : « Arrêtez-vous au
//           milieu d'une allée étroite »)
// ============================================================================
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

public static class TestAlleeEtroite
{
    [MenuItem("TP/Test : allée étroite")]
    static void Creer()
    {
        var parent = new GameObject("Test_AlleeEtroite").transform;
        Undo.RegisterCreatedObjectUndo(parent.gameObject, "Allée étroite de test");
        Cloison(parent, new Vector3(12.2f, 1f, 7.2f), new Vector3(24.4f, 2f, 0.3f));   // de x 0 à 24,4
        Cloison(parent, new Vector3(29.6f, 1f, 7.2f), new Vector3(7.2f, 2f, 0.3f));    // de x 26,0 à 33,2
        if (!Application.isPlaying) EditorSceneManager.MarkSceneDirty(parent.gameObject.scene);
        Selection.activeGameObject = parent.gameObject;
        Debug.Log("Allée étroite de test créée (passage x 24,4 -> 26,0 en z 7,2)");
    }

    static void Cloison(Transform parent, Vector3 position, Vector3 taille)
    {
        var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
        c.name = "Cloison_Test";
        c.transform.SetParent(parent);
        c.transform.position = position;
        c.transform.localScale = taille;
        var o = c.AddComponent<NavMeshObstacle>();
        o.carving = true;
        o.carveOnlyStationary = false;
    }
}
