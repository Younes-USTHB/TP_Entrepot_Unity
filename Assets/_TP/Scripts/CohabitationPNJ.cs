// ============================================================================
// CohabitationPNJ.cs
// Rôle    : adapter les opérateurs (PNJ) au visiteur incarné. Trois réactions :
//   1. Annoncer   : le visiteur regarde l'opérateur à moins de 4 m ET l'opérateur
//                   le voit -> la bulle affiche son activité, sa tête se tourne un
//                   instant vers le visiteur ; il continue de travailler.
//   2. Demander   : aucun chemin ne contourne le visiteur (Bloque = vrai) et le
//                   visiteur est à moins de 2 m -> l'opérateur s'arrête, lui demande
//                   de se décaler, puis le remercie quand le passage se libère.
//   3. Contourner : un chemin existe autour du visiteur -> l'opérateur passe,
//                   ralentit à moins de 1,2 m et prévient « Je passe derrière vous. »
// Une seule décision, prise par le NavMesh : chemin complet (contourner) ou
// partiel (demander). Manutentionnaire la calcule déjà et l'expose dans Bloque.
// Lit Activite et Bloque de Manutentionnaire (séance 2) et réutilise la bulle
// de la séance 1 (ReactionApproche).
// Séance  : TP3 — Incarner un opérateur parmi les autres (Adapter les PNJ)
// Principes mobilisés :
//   - CM4 : perception bornée, un PNJ ne réagit qu'à ce qu'il voit
//           (champ de vision de 120°, portée de 6 m, ligne de vue).
//   - CM3 : distances et regard (zones de Hall : jamais sous 0,45 m).
//   - TD4 : obstacle mobile (NavMesh Obstacle du visiteur) et chemin partiel.
// À placer sur la racine de chaque opérateur (A, B et C).
// ============================================================================
using UnityEngine;
using UnityEngine.AI;   // NavMeshAgent : pour arrêter ou ralentir l'opérateur
using TMPro;            // TMP_Text : le texte de la bulle

public class CohabitationPNJ : MonoBehaviour
{
    // --- Liens vers les scripts et objets des séances 1 et 2 ----------------------
    // Remplis automatiquement par Reset() quand on ajoute le composant.
    [Header("Liens (remplis automatiquement à l'ajout)")]
    [SerializeField] Manutentionnaire manutentionnaire; // séance 2 : Activite et Bloque (absent sur l'opérateur A)
    [SerializeField] ReactionApproche reaction;         // séance 1 : accueil du visiteur à moins de 2 m
    [SerializeField] GameObject bulle;                  // la bulle de la séance 1 (objet « Bulle »)
    [SerializeField] TMP_Text texteBulle;               // son texte
    [SerializeField] Animator animator;                 // pour trouver l'os de la tête
    // Activité affichée quand l'opérateur n'a pas de Manutentionnaire (opérateur A)
    [SerializeField, TextArea] string activiteParDefaut = "Je vérifie la nouvelle implantation";

    // --- Perception de l'opérateur (valeurs du sujet) ------------------------------
    [Header("Perception")]
    [SerializeField] LayerMask calquesDecor = 1;    // calques qui cachent le visiteur : le décor seulement (Default)
    [SerializeField] float distanceVue = 6f;        // l'opérateur ne voit pas au-delà de 6 m
    [SerializeField] float demiChampVision = 60f;   // ±60° autour de son regard = champ de 120°
    [SerializeField] float angleRegarde = 15f;      // le visiteur « regarde » l'opérateur à moins de 15°

    // --- Distances qui déclenchent les réactions (valeurs du sujet) ----------------
    [Header("Distances")]
    [SerializeField] float distanceAnnonce = 4f;          // annoncer son activité
    [SerializeField] float distancePassage = 2f;          // demander le passage
    [SerializeField] float distanceContournement = 1.2f;  // ralentir et prévenir
    [SerializeField] float distanceMinCroisement = 0.45f; // zone intime de Hall : à ne jamais franchir

    // --- Durées et vitesse ----------------------------------------------------------
    [Header("Comportement")]
    [SerializeField] float dureeAnnonce = 3f;       // s d'affichage de l'activité dans la bulle
    [SerializeField] float dureeRegard = 1.5f;      // s : la tête se tourne « un instant »
    [SerializeField] float dureeMerci = 2f;         // s d'affichage du remerciement
    [SerializeField] float facteurRalenti = 0.4f;   // vitesse × 0,4 en passant près du visiteur

    // --- Affichage dans l'Inspector pour tester (modifié par le script) -------------
    [Header("Mesures (lecture seule)")]
    [SerializeField] string etat = "-";                 // réaction en cours
    [SerializeField] float distanceVisiteur;            // distance au sol opérateur-visiteur, en m
    [SerializeField] float distanceMinObservee = 99f;   // plus petite distance vue pendant que l'opérateur marche

    // Phrases dites par l'opérateur
    const string Passage = "Pardon, pouvez-vous me laisser passer ?";
    const string Merci = "Merci !";
    const string Derriere = "Je passe derrière vous.";

    // --- État interne ---------------------------------------------------------------
    Transform visiteur;          // la caméra du casque (Camera.main)
    Vector3 derniereVisiteur;    // position du visiteur à l'image précédente (détecter une téléportation)
    float finIgnorer;            // jusqu'à quand ne pas mesurer (juste après une téléportation)
    NavMeshAgent agent;          // l'agent de l'opérateur (null pour l'opérateur A, qui ne se déplace pas)
    Transform osTete;            // os de la tête de l'opérateur = ses « yeux »
    float vitesseBase;           // vitesse normale de l'agent, pour la remettre après le ralenti

    string message;              // phrase affichée par ce script ; null = rien à dire
    float finMessage;            // heure à laquelle la phrase disparaît
    bool bulleTenue;             // vrai si c'est ce script qui affiche la bulle en ce moment
    float finRegard = -1f;       // heure jusqu'à laquelle la tête reste tournée vers le visiteur
    float poidsRegard;           // 0 = tête normale, 1 = tête tournée vers le visiteur (transition douce)
    float prochaineAnnonce;      // pas de nouvelle annonce avant cette heure
    bool regardeAvant;           // le visiteur regardait-il l'opérateur à l'image précédente ?
    bool demandeFaite;           // l'opérateur a demandé le passage et attend que ça se libère
    bool arretForce;             // c'est ce script qui a arrêté l'agent
    bool ralenti;                // c'est ce script qui a ralenti l'agent
    bool annonceContournementFaite; // « Je passe derrière vous » déjà dit pour ce croisement

    // Appelé par Unity quand on ajoute le composant (ou via Reset dans son menu ⋮) :
    // va chercher tout seul les scripts et la bulle sur le même opérateur.
    void Reset()
    {
        manutentionnaire = GetComponent<Manutentionnaire>();
        reaction = GetComponent<ReactionApproche>();
        animator = GetComponent<Animator>();
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
            if (t.name == "Bulle") { bulle = t.gameObject; break; }
        if (bulle != null) texteBulle = bulle.GetComponentInChildren<TMP_Text>(true);
    }

    void Start()
    {
        if (animator == null) animator = GetComponent<Animator>();
        agent = GetComponent<NavMeshAgent>();
        if (agent != null) vitesseBase = agent.speed;
        if (animator != null && animator.isHuman) osTete = animator.GetBoneTransform(HumanBodyBones.Head);
    }

    // Activité à annoncer : celle de Manutentionnaire (« Je porte un carton… »), sinon celle par défaut
    string Activite => manutentionnaire != null && !string.IsNullOrEmpty(manutentionnaire.Activite)
        ? manutentionnaire.Activite : activiteParDefaut;

    // Position des yeux de l'opérateur (os de la tête, ou 1,6 m au-dessus des pieds à défaut)
    Vector3 Yeux => osTete != null ? osTete.position : transform.position + Vector3.up * 1.6f;

    // =================================================================================
    // Les deux tests de perception donnés dans le sujet
    // =================================================================================

    // L'opérateur voit-il le visiteur ? Moins de 6 m, champ de 120°, rien entre eux.
    bool VoitLeVisiteur()
    {
        Vector3 vers = visiteur.position - Yeux;                   // des yeux de l'opérateur au casque
        if (vers.magnitude > distanceVue) return false;            // trop loin
        Vector3 plat = Vector3.ProjectOnPlane(vers, Vector3.up);   // direction à l'horizontale
        if (Vector3.Angle(transform.forward, plat) > demiChampVision) return false; // hors du champ de vision
        // Ligne de vue : un rayon entre les deux qui ne touche que le décor (calquesDecor).
        // Il part 0,2 m devant les yeux et s'arrête 0,4 m avant le casque, pour ne toucher
        // ni l'opérateur lui-même ni le Character Controller du visiteur.
        Vector3 dir = vers.normalized;
        Vector3 depart = Yeux + dir * 0.2f;
        Vector3 arrivee = visiteur.position - dir * 0.4f;
        return !Physics.Linecast(depart, arrivee, calquesDecor, QueryTriggerInteraction.Ignore);
    }

    // Le visiteur regarde-t-il l'opérateur ? Moins de 15° entre son regard et la direction de l'opérateur.
    bool EstRegarde()
    {
        Vector3 versPNJ = Yeux - visiteur.position;
        return Vector3.Angle(visiteur.forward, versPNJ) < angleRegarde;
    }

    // =================================================================================
    // Boucle principale : une décision par image, dans l'ordre de priorité
    //   demander le passage > contourner > annoncer
    // =================================================================================
    void Update()
    {
        // Le visiteur = la caméra du casque (trouvée une fois)
        if (visiteur == null)
        {
            if (Camera.main == null) return;
            visiteur = Camera.main.transform;
        }

        // Distance au sol entre l'opérateur et le visiteur (on ignore la hauteur)
        Vector3 plat = visiteur.position - transform.position;
        plat.y = 0f;
        distanceVisiteur = plat.magnitude;

        // L'opérateur marche-t-il ? (vitesse de l'agent > 0,1 m/s)
        bool enMarche = agent != null && agent.enabled && agent.velocity.sqrMagnitude > 0.01f;

        // Mesure de la distance minimale lors des croisements (demandée par le sujet).
        // Un saut du visiteur de plus de 0,5 m en une image est une téléportation, pas un
        // croisement : on ne mesure pas pendant 1 s.
        if ((visiteur.position - derniereVisiteur).sqrMagnitude > 0.25f) finIgnorer = Time.time + 1f;
        derniereVisiteur = visiteur.position;
        if (enMarche && Time.time > finIgnorer) distanceMinObservee = Mathf.Min(distanceMinObservee, distanceVisiteur);

        // La décision du NavMesh, calculée par Manutentionnaire : vrai si aucun chemin complet
        bool bloque = manutentionnaire != null && manutentionnaire.Bloque;

        // ---- 2. DEMANDER LE PASSAGE (priorité la plus haute) ----------------------
        if (bloque && distanceVisiteur < distancePassage)
        {
            // L'opérateur s'arrête net
            if (agent != null && agent.enabled) { agent.isStopped = true; arretForce = true; }
            // Première image de la demande : il se tourne vers le visiteur
            if (!demandeFaite) { demandeFaite = true; Regarder(dureeRegard * 2f); }
            // La phrase reste affichée tant que la situation dure (prolongée à chaque image)
            Dire(Passage, 0.2f);
            etat = "Demande le passage";
        }
        else
        {
            // Plus de raison de rester arrêté : on rend la main à Manutentionnaire
            if (arretForce && agent != null && agent.enabled) agent.isStopped = false;
            arretForce = false;

            if (demandeFaite && !bloque)
            {
                // Le chemin s'est libéré après une demande : il remercie
                demandeFaite = false;
                Dire(Merci, dureeMerci);
                Regarder(dureeMerci);
                etat = "Remercie";
            }
            else if (demandeFaite && distanceVisiteur >= distanceAnnonce)
                demandeFaite = false;  // le visiteur est parti loin et c'est toujours bloqué : rien à dire
            // (entre 2 et 4 m on garde la demande en mémoire : un visiteur qui fait un grand pas
            //  de côté doit être remercié quand Manutentionnaire recalcule le chemin)
        }

        // ---- 3. CONTOURNER : chemin complet, opérateur en marche, visiteur tout près ----
        if (!bloque && enMarche && distanceVisiteur < distanceContournement)
        {
            // Ralentir (une seule fois, on garde la vitesse normale pour la remettre)
            if (!ralenti) { ralenti = true; agent.speed = vitesseBase * facteurRalenti; }
            // Prévenir une seule fois par croisement
            if (!annonceContournementFaite)
            {
                annonceContournementFaite = true;
                Dire(Derriere, 2f);
                Regarder(dureeRegard);
            }
            etat = "Contourne (ralenti)";
        }
        else if (ralenti && distanceVisiteur > distanceContournement + 0.4f)
        {
            // Visiteur dépassé (au-delà de 1,6 m) : vitesse normale.
            // L'écart de 0,4 m (hystérésis) évite d'alterner ralenti/normal à 1,2 m pile.
            ralenti = false;
            agent.speed = vitesseBase;
            annonceContournementFaite = false;
        }

        // ---- Garde-fou, quel que soit l'état : jamais sous 0,45 m (zone intime de Hall) ----
        // Si l'opérateur s'approche à moins de 0,65 m, on retire de sa vitesse la part dirigée
        // vers le visiteur : il glisse sur le côté au lieu d'entrer dans la zone intime.
        if (enMarche && distanceVisiteur < distanceMinCroisement + 0.2f)
        {
            Vector3 versVisiteur = plat.normalized;
            float approche = Vector3.Dot(agent.velocity, versVisiteur);  // vitesse vers le visiteur
            if (approche > 0f) agent.velocity -= versVisiteur * approche;
        }

        // ---- 1. ANNONCER son activité ----------------------------------------------
        // Conditions du sujet : à moins de 4 m, le visiteur le regarde ET l'opérateur le voit
        bool regarde = distanceVisiteur < distanceAnnonce && EstRegarde() && VoitLeVisiteur();
        // On annonce au moment où le visiteur commence à regarder (front montant), pas en boucle,
        // seulement si aucune autre phrase n'est en cours
        if (regarde && !regardeAvant && Time.time >= prochaineAnnonce && message == null)
        {
            Dire(Activite, dureeAnnonce);   // la bulle affiche l'activité ; l'opérateur continue
            Regarder(dureeRegard);          // sa tête se tourne un instant vers le visiteur
            prochaineAnnonce = Time.time + dureeAnnonce + 2f;   // pas de nouvelle annonce avant 5 s
            etat = "Annonce : " + Activite;
        }
        regardeAvant = regarde;

        // Rien de particulier : on affiche simplement l'état dans l'Inspector
        if (message == null && !ralenti && !demandeFaite) etat = bloque ? "Bloqué (visiteur loin)" : "Travaille";

        MettreAJourBulle();
    }

    // Prépare une phrase à afficher pendant « duree » secondes
    void Dire(string texte, float duree)
    {
        // Trace dans la Console à chaque nouvelle phrase (pratique pour tester)
        if (texte != message) Debug.Log($"[Cohabitation] {name} : « {texte} » (visiteur à {distanceVisiteur:F2} m)");
        message = texte;
        finMessage = Mathf.Max(finMessage, Time.time + duree);
        if (texteBulle != null && bulleTenue) texteBulle.text = texte;
    }

    // Tourne la tête vers le visiteur pendant « duree » secondes (appliqué dans LateUpdate)
    void Regarder(float duree) => finRegard = Mathf.Max(finRegard, Time.time + duree);

    // Affiche, oriente ou masque la bulle de la séance 1
    void MettreAJourBulle()
    {
        if (message != null && Time.time > finMessage) message = null;   // phrase terminée
        if (bulle == null) return;

        // Partage de la bulle : quand ReactionApproche (séance 1) accueille le visiteur au poste,
        // c'est elle qui parle ; ce script ne touche pas à la bulle.
        bool seance1Engagee = reaction != null && reaction.isActiveAndEnabled && reaction.Engage;
        bool veutBulle = message != null && !seance1Engagee;

        if (veutBulle)
        {
            if (!bulle.activeSelf) bulle.SetActive(true);
            if (texteBulle != null && texteBulle.text != message) texteBulle.text = message;
            // la bulle se tourne vers le visiteur pour qu'il puisse la lire
            bulle.transform.rotation = Quaternion.LookRotation(bulle.transform.position - visiteur.position);
            bulleTenue = true;
        }
        else if (bulleTenue)
        {
            // Fin de la phrase : on masque la bulle (sauf si la séance 1 vient de la reprendre)
            bulleTenue = false;
            if (!seance1Engagee) bulle.SetActive(false);
        }
    }

    // Rotation de la tête vers le visiteur. Faite dans LateUpdate, c'est-à-dire APRÈS
    // l'Animator et l'IK : elle s'ajoute à l'animation sans l'interrompre (il continue de travailler).
    void LateUpdate()
    {
        if (osTete == null || visiteur == null) return;

        // Poids du regard : monte vers 1 ou descend vers 0 en 0,3 s (pas de rotation brusque)
        bool regarder = Time.time < finRegard;
        poidsRegard = Mathf.MoveTowards(poidsRegard, regarder ? 1f : 0f, Time.deltaTime / 0.3f);
        if (poidsRegard <= 0f) return;

        // Direction du visiteur exprimée dans le repère du corps de l'opérateur
        Vector3 vers = visiteur.position - osTete.position;
        Vector3 local = transform.InverseTransformDirection(vers.normalized);
        // Angles limités comme un cou humain : ±70° à gauche/droite, ±30° en haut/bas
        float lacet = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -70f, 70f);
        float tangage = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(local.y, -1f, 1f)) * Mathf.Rad2Deg, -30f, 30f);
        // Rotation à ajouter à la tête pour passer de « regarde devant » à « regarde le visiteur »
        Quaternion vise = transform.rotation * Quaternion.Euler(tangage, lacet, 0f);
        Quaternion delta = vise * Quaternion.Inverse(transform.rotation);
        // On l'applique en partie (poidsRegard) par-dessus la pose de l'animation
        osTete.rotation = Quaternion.Slerp(Quaternion.identity, delta, poidsRegard) * osTete.rotation;
    }

    // Si le composant est désactivé, on remet l'agent et la bulle dans leur état normal
    void OnDisable()
    {
        if (agent != null && agent.enabled)
        {
            if (ralenti) agent.speed = vitesseBase;
            if (arretForce) agent.isStopped = false;
        }
        ralenti = arretForce = false;
        if (bulleTenue && bulle != null) bulle.SetActive(false);
        bulleTenue = false;
    }

    // Menu ⋮ du composant : remettre la mesure de distance minimale à zéro avant un test
    [ContextMenu("Remettre la mesure à zéro")]
    void RemettreMesure() => distanceMinObservee = 99f;

    // Dans la vue Scene, opérateur sélectionné : cercles des 3 distances
    // (jaune 4 m annonce, orange 2 m passage, rouge 1,2 m contournement)
    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.8f, 0f, 0.6f);
        Gizmos.DrawWireSphere(transform.position, distanceAnnonce);
        Gizmos.color = new Color(1f, 0.3f, 0f, 0.8f);
        Gizmos.DrawWireSphere(transform.position, distancePassage);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, distanceContournement);
    }
}
