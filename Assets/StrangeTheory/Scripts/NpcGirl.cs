using UnityEngine;

namespace StrangeTheory
{
    /// <summary>
    /// Placeholder component for Alice, the girl NPC.
    ///
    /// Stage 1 (current build): she is placed in the scene by
    /// Tools > Strange Theory > Build Main Scene, an Animator playing the
    /// "Idle" state is attached, and a capsule collider lets the player
    /// bump into her / raycast her later.
    ///
    /// Later stages will hook real interaction up here, e.g.:
    ///   player presses E while looking at her (inside interactionRange)
    ///   -> switch her Animator to "SittingTalking" / "Laughing" etc.
    ///   -> start the dialogue system.
    /// The <see cref="Interact"/> method below is the intended entry point.
    /// </summary>
    public class NpcGirl : MonoBehaviour
    {
        [Header("NPC")]
        public string npcName = "Alice";

        [Tooltip("Distance (metres) at which the player will later be able to interact with her.")]
        public float interactionRange = 3f;

        [Header("Animation")]
        public Animator animator;

        [Tooltip("AnimatorController state name played by default. The builder creates this state from GameAnimations/Idle.fbx.")]
        public string idleStateName = "Idle";

        private void Awake()
        {
            if (animator == null)
            {
                animator = GetComponent<Animator>();
                if (animator == null)
                {
                    animator = GetComponentInChildren<Animator>(true);
                }
            }
        }

        private void Start()
        {
            PlayIdle();
        }

        /// <summary>Play the idle animation (current behaviour).</summary>
        public void PlayIdle()
        {
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                animator.Play(idleStateName, 0, 0f);
            }
        }

        /// <summary>
        /// Called later by the interaction system (e.g. pressing E near her).
        /// For now it only logs, so Stage 1 stays a simple walk-around scene.
        /// </summary>
        public void Interact()
        {
            Debug.Log("[Strange Theory][NPC] Player interacted with " + npcName + ". Dialogue/interaction will be added in a later step.");
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 1f, interactionRange);
        }
    }
}
