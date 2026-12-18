// ============================================================================
// CorpsSuitTete.cs
// Rôle    : le corps de l'opérateur incarné suit la tête du visiteur (casque).
//           Le corps est replacé chaque image sous la tête, sans lissage de
//           position : après une téléportation il est déjà sous la tête, il ne
//           glisse pas jusqu'à elle. Il ne pivote que si l'écart de cap dépasse
//           un seuil (comme un humain qui tourne la tête avant le buste).
//           Touche C : calibration (taille du visiteur, cap, rotation de la tête).
// Séance  : TP3 — Incarner un opérateur (recette du TD5)
// Principes mobilisés :
//   - TD5 / CM2 : incarnation à trois points (tête + deux mains), IK des bras
//     par Two Bone IK, tête par Multi-Parent sur Tete_Cible.
//   - CM1 : mise à l'échelle de l'avatar sur la taille réelle de l'utilisateur.
// À placer sur la racine de l'avatar (avec son Animator), qui n'est PAS enfant
// de l'XR Origin.
// MODIF par rapport au TD5 : DefaultExecutionOrder(1000), pour que le corps soit
// placé après la locomotion et la téléportation de l'image (pas d'image de retard).
// ============================================================================
using System.Collections;                 // IEnumerator, pour la coroutine Calibrer()
using UnityEngine;
using UnityEngine.Animations.Rigging;     // type Rig (le Rig IK qui porte les 3 contraintes)
using UnityEngine.InputSystem;            // Keyboard / Key : lecture de la touche C (nouvel Input System)

// Ce script s'exécute APRÈS les scripts d'ordre 0 (locomotion, téléportation de l'XR Origin) :
// quand il place le corps, la tête est déjà à sa position finale pour cette image.
[DefaultExecutionOrder(1000)]
// Unity ajoute un Animator s'il manque : on en a besoin pour trouver l'os de la tête.
[RequireComponent(typeof(Animator))]
public class CorpsSuitTete : MonoBehaviour
{
    // --- Références à remplir dans l'Inspector -------------------------------------
    [SerializeField] Transform cameraXR;            // Main Camera de l'XR Origin = la tête réelle (casque)
    [SerializeField] Transform teteCible;           // Tete_Cible, enfant de la caméra : là où doit être la tête de l'avatar
    [SerializeField] Transform sol;                 // racine de l'XR Origin : donne la hauteur du sol
    [SerializeField] Rig rigIK;                     // Rig IK (mains + tête), coupé un instant pendant la calibration

    // --- Réglages -----------------------------------------------------------------
    [SerializeField] float seuilRotation = 25f;     // ° d'écart entre regard et buste avant que le buste se mette à tourner
    [SerializeField] float vitesseRotation = 5f;    // vitesse à laquelle le buste rattrape le regard
    [SerializeField] Key toucheCalibration = Key.C; // touche de calibration demandée par le sujet

    // --- Valeurs calculées une fois au démarrage (Awake) ----------------------------
    Transform osTete;           // l'os « Head » du squelette humanoïde de l'avatar
    Vector3 echelleInitiale;    // échelle d'origine de l'avatar (sert de base à la calibration)
    float hauteurTeteAvatar;    // hauteur de la tête de l'avatar au-dessus de ses pieds, à l'échelle d'origine
    Vector3 teteDansCorps;      // décalage horizontal de la tête par rapport à la racine, dans le repère du corps
    bool tourne;                // vrai tant que le buste est en train de rattraper le regard

    void Awake()
    {
        // Avatar humanoïde : on demande l'os de la tête sans connaître son nom (mixamorig:Head…)
        osTete = GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);
        echelleInitiale = transform.localScale;

        // Hauteur de la tête au-dessus des pieds (racine de l'avatar posée au sol)
        hauteurTeteAvatar = osTete.position.y - transform.position.y;

        // Position de la tête exprimée dans le repère local du corps…
        teteDansCorps = transform.InverseTransformPoint(osTete.position);
        // …dont on ne garde que l'avance horizontale (la tête est un peu devant la racine) :
        // la hauteur, elle, est imposée par le sol dans Placer().
        teteDansCorps.y = 0f;
    }

    void Update()
    {
        // 1. Touche C pressée à cette image ? -> on lance la calibration (coroutine sur plusieurs images)
        if (Keyboard.current != null && Keyboard.current[toucheCalibration].wasPressedThisFrame)
            StartCoroutine(Calibrer());

        // 2. Rotation du buste : on prend la direction du regard, aplatie sur le sol
        //    (on ignore si on regarde en haut ou en bas, seul le cap compte).
        Vector3 cap = Vector3.ProjectOnPlane(cameraXR.forward, Vector3.up);
        if (cap.sqrMagnitude > 1e-4f)               // sinon on regarde pile en haut ou en bas : cap indéfini
        {
            cap.Normalize();
            float ecart = Vector3.Angle(transform.forward, cap);  // angle entre le buste et le regard

            // Au-delà du seuil (25°), le buste commence à tourner. En dessous, seule la tête
            // tourne (grâce au Multi-Parent) : on peut regarder à côté sans que tout le corps pivote.
            if (ecart > seuilRotation) tourne = true;
            if (tourne)
            {
                // Rotation progressive (Slerp) vers le regard : pas de saut brusque du corps
                transform.rotation = Quaternion.Slerp(transform.rotation,
                    Quaternion.LookRotation(cap, Vector3.up), vitesseRotation * Time.deltaTime);
                // Quand le buste est presque aligné (< 2°), on arrête de tourner
                if (ecart < 2f) tourne = false;
            }
        }

        // 3. Position du corps : recalculée à chaque image
        Placer();
    }

    // Met le corps sous la tête. Position IMPOSÉE (pas de Lerp) : c'est ce qui évite la glissade
    // après une téléportation, le corps est sous la tête dès l'image suivante.
    void Placer()
    {
        // On part de la tête cible et on recule du décalage tête/racine (converti dans le repère
        // monde avec la rotation et l'échelle actuelles du corps) : on obtient l'emplacement des pieds.
        Vector3 p = teteCible.position - transform.TransformVector(teteDansCorps);
        // Horizontalement sous la tête, verticalement posé sur le sol
        transform.position = new Vector3(p.x, sol.position.y, p.z);
    }

    // Calibration (touche C) : adapte l'avatar à la personne qui porte le casque.
    // C'est une coroutine car elle doit attendre deux images (yield) au milieu.
    IEnumerator Calibrer()
    {
        // a) Taille : hauteur réelle des yeux du visiteur au-dessus du sol…
        float hauteur = teteCible.position.y - sol.position.y;
        // …et mise à l'échelle de l'avatar pour que sa tête soit à cette hauteur
        transform.localScale = echelleInitiale * (hauteur / hauteurTeteAvatar);

        // b) Orientation : le corps regarde immédiatement là où regarde le visiteur
        Vector3 cap = Vector3.ProjectOnPlane(cameraXR.forward, Vector3.up).normalized;
        transform.rotation = Quaternion.LookRotation(cap, Vector3.up);
        Placer();

        // c) Rotation de la tête : on coupe l'IK pour retrouver la pose naturelle de l'animation
        float poids = rigIK.weight;
        rigIK.weight = 0f;
        yield return null;      // on attend 2 images pour que l'Animator ait réévalué la pose
        yield return null;      // sans l'IK (sinon on lirait la rotation imposée par Tete_IK)
        // La rotation « naturelle » de l'os de la tête devient celle de Tete_Cible :
        // en regardant droit devant, la tête de l'avatar regarde droit devant, sans être tordue.
        teteCible.rotation = osTete.rotation;
        rigIK.weight = poids;   // on remet l'IK

        Debug.Log($"Calibration : tête à {hauteur:F2} m du sol, échelle × {hauteur / hauteurTeteAvatar:F2}");
    }
}
