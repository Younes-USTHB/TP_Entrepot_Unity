// ============================================================================
// Reception.cs
// Rôle    : fait arriver le camion au quai (touche T), puis distribue les tâches
//           de manutention. Une tâche = un carton de la palette de réception et
//           le nouvel emplacement où le déposer.
// Séance  : TP2 — La réception d'un camion
// Principes mobilisés :
//   - TD4 : le camion porte un NavMesh Obstacle (Carve, Carve Only Stationary) :
//           immobile au quai, il creuse le NavMesh sans nouvelle cuisson.
//   - Organisation : deux files (Queue) servies à la demande, dans l'ordre de la
//           liste des emplacements (ordre de remplissage de la nouvelle organisation).
// Script fourni par le sujet, non modifié.
// ============================================================================
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class Reception : MonoBehaviour
{
    public sealed class Tache { public Transform Carton; public Transform Emplacement; }

    [SerializeField] Transform camion;              // porte un NavMesh Obstacle (Carve, Carve Only Stationary)
    [SerializeField] Transform pointQuai;           // position du camion à quai
    [SerializeField] float vitesseCamion = 3f;      // m/s
    [SerializeField] List<Transform> cartons;       // sur la palette du quai
    [SerializeField] List<Transform> emplacements;  // nouveaux emplacements, dans l'ordre de remplissage

    public static Reception Instance { get; private set; }
    public bool CamionAQuai { get; private set; }

    readonly Queue<Transform> cartonsLibres = new();
    readonly Queue<Transform> emplacementsLibres = new();
    bool enRoute;

    void Awake()
    {
        Instance = this;
        foreach (Transform c in cartons) c.gameObject.SetActive(false);
    }

    void Update()
    {
        if (!enRoute && Keyboard.current != null && Keyboard.current.tKey.wasPressedThisFrame)
            StartCoroutine(FaireArriver());
    }

    IEnumerator FaireArriver()
    {
        enRoute = true;
        while ((camion.position - pointQuai.position).sqrMagnitude > 1e-4f)
        {
            camion.position = Vector3.MoveTowards(camion.position, pointQuai.position, vitesseCamion * Time.deltaTime);
            yield return null;
        }
        // le déchargement n'est pas animé : les cartons apparaissent sur la palette du quai
        foreach (Transform c in cartons) { c.gameObject.SetActive(true); cartonsLibres.Enqueue(c); }
        foreach (Transform e in emplacements) emplacementsLibres.Enqueue(e);
        CamionAQuai = true;
        Debug.Log($"[Réception] Camion à quai : {cartonsLibres.Count} cartons à ranger");
    }

    // appelé par un opérateur libre ; null s'il n'y a rien à faire
    public Tache DemanderTache()
    {
        if (!CamionAQuai || cartonsLibres.Count == 0 || emplacementsLibres.Count == 0) return null;
        return new Tache { Carton = cartonsLibres.Dequeue(), Emplacement = emplacementsLibres.Dequeue() };
    }
}
