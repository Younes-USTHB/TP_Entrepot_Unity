// ============================================================================
// Manutentionnaire.cs
// Rôle    : cycle de manutention d'un opérateur : aller au carton, le saisir,
//           le porter, le déposer, recommencer ; retour au poste quand il n'y a
//           plus de tâche. Expose Activite et Bloque, lus à la séance 3.
// Séance  : TP2 — La réception d'un camion
// Principes mobilisés :
//   - TD3 : locomotion sans glissement (Blend Tree sur Vitesse, clips In Place).
//   - TD4 : NavMesh Agent (type Humain), chemin partiel => attente (Bloque).
//   - TD2 : gestes calés par Animation Events (Saisie, Depot), mains placées
//           par IK (RigPortage, deux Two Bone IK), couche du haut du corps
//           avec un Avatar Mask (Portage).
//   - CM3 : objet rattaché au corps (PointDePortage sous l'os de la poitrine).
// À placer sur la racine de l'opérateur, avec son Animator et son NavMesh Agent :
// Unity n'appelle les fonctions des Animation Events que sur cet objet.
// Script fourni par le sujet, non modifié.
// ============================================================================
using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Animations.Rigging;

[RequireComponent(typeof(NavMeshAgent))]
public class Manutentionnaire : MonoBehaviour
{
    [SerializeField] Animator animator;
    [SerializeField] Transform pointDePortage;      // enfant de l'os de la poitrine
    [SerializeField] Rig rigPortage;                // Two Bone IK des deux mains sur le carton
    [SerializeField] ReactionApproche reaction;     // séance 1, coupée pendant la manutention
    [SerializeField] string activiteAuPoste = "Je vérifie la nouvelle implantation";

    public string Activite { get; private set; }    // ce que fait l'opérateur, lu à la séance 3
    public bool Bloque { get; private set; }        // vrai quand aucun chemin n'atteint le but

    NavMeshAgent agent;
    Vector3 poste;
    Quaternion orientationPoste;
    Reception.Tache tache;
    Transform cartonEnMain;
    bool saisieFaite, depotFait;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        if (animator == null) animator = GetComponent<Animator>();
        poste = transform.position;
        orientationPoste = transform.rotation;
        Activite = activiteAuPoste;
    }

    void Start()
    {
        animator.SetBool("AuPoste", true);
        StartCoroutine(Cycle());
    }

    void Update() => animator.SetFloat("Vitesse", agent.velocity.magnitude, 0.1f, Time.deltaTime);

    IEnumerator Cycle()
    {
        while (true)
        {
            tache = Reception.Instance != null ? Reception.Instance.DemanderTache() : null;
            if (tache == null)
            {
                if ((transform.position - poste).sqrMagnitude > 0.25f)
                {
                    Activite = "Je retourne à mon poste";
                    yield return Aller(poste);
                    yield return Tourner(poste + orientationPoste * Vector3.forward);
                    animator.SetBool("AuPoste", true);
                    if (reaction != null) reaction.enabled = true;
                }
                Activite = activiteAuPoste;
                yield return new WaitForSeconds(1f);
                continue;
            }

            // la réaction de la séance 1 ne doit pas tourner le corps pendant la manutention
            if (reaction != null) reaction.enabled = false;
            animator.SetBool("AuPoste", false);

            Activite = "Je vais chercher un carton au quai";
            yield return Aller(tache.Carton.position);
            yield return Tourner(tache.Carton.position);

            Activite = "Je prends un carton";
            saisieFaite = false;
            animator.SetTrigger("Saisir");
            yield return new WaitUntil(() => saisieFaite);   // événement « Saisie » du clip

            Activite = $"Je porte un carton vers {tache.Emplacement.name}";
            animator.SetBool("Porte", true);
            yield return Aller(tache.Emplacement.position);
            yield return Tourner(tache.Emplacement.position);

            Activite = "Je dépose le carton";
            depotFait = false;
            animator.SetTrigger("Deposer");
            yield return new WaitUntil(() => depotFait);     // événement « Depot » du clip
            animator.SetBool("Porte", false);
        }
    }

    // aller au point du NavMesh le plus proche du but ; attendre tant que le passage est bloqué
    IEnumerator Aller(Vector3 but)
    {
        var filtre = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
        if (!NavMesh.SamplePosition(but, out NavMeshHit hit, 1.5f, filtre))
        {
            Debug.LogWarning($"{name} : aucun point du NavMesh près de {but}");
            yield break;
        }
        agent.isStopped = false;
        agent.SetDestination(hit.position);
        while (true)
        {
            if (agent.pathPending) { yield return null; continue; }
            Bloque = agent.pathStatus != NavMeshPathStatus.PathComplete;
            if (Bloque)
            {
                agent.isStopped = true;                 // attendre que le passage se libère
                yield return new WaitForSeconds(0.5f);
                agent.isStopped = false;
                agent.SetDestination(hit.position);     // redemander un chemin
                continue;
            }
            if (agent.remainingDistance <= agent.stoppingDistance) break;
            yield return null;
        }
        Bloque = false;
    }

    IEnumerator Tourner(Vector3 cible)
    {
        Vector3 dir = cible - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 1e-4f) yield break;
        Quaternion vise = Quaternion.LookRotation(dir);
        agent.updateRotation = false;
        while (Quaternion.Angle(transform.rotation, vise) > 3f)
        {
            transform.rotation = Quaternion.RotateTowards(transform.rotation, vise, 240f * Time.deltaTime);
            yield return null;
        }
        agent.updateRotation = true;
    }

    // événement d'animation « Saisie » : les mains touchent le carton
    public void Saisie()
    {
        cartonEnMain = tache.Carton;
        cartonEnMain.SetParent(pointDePortage, true);
        StartCoroutine(Caler(cartonEnMain));
        if (rigPortage != null) rigPortage.weight = 1f;
        saisieFaite = true;
    }

    // événement d'animation « Depot » : le carton touche son emplacement
    public void Depot()
    {
        cartonEnMain.SetParent(tache.Emplacement, true);
        StartCoroutine(Caler(cartonEnMain));
        cartonEnMain = null;
        if (rigPortage != null) rigPortage.weight = 0f;
        depotFait = true;
    }

    // amener l'objet en douceur à l'origine de son nouveau parent
    IEnumerator Caler(Transform objet, float duree = 0.4f)
    {
        Vector3 p0 = objet.localPosition;
        Quaternion r0 = objet.localRotation;
        for (float t = 0f; t < 1f; t += Time.deltaTime / duree)
        {
            objet.localPosition = Vector3.Lerp(p0, Vector3.zero, t);
            objet.localRotation = Quaternion.Slerp(r0, Quaternion.identity, t);
            yield return null;
        }
        objet.localPosition = Vector3.zero;
        objet.localRotation = Quaternion.identity;
    }
}
