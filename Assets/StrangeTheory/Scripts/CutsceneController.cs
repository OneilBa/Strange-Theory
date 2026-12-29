using System.Collections;
using UnityEngine;

namespace StrangeTheory
{
    /// <summary>
    /// Entrance cutscene for Strange Theory.
    ///
    /// Flow:
    ///   1. Play starts on a black screen that slowly fades in. The player
    ///      is standing just outside the house entrance.
    ///   2. The player walks into the house and crosses this trigger.
    ///   3. Player control is locked, the camera gently turns to Alice,
    ///      Alice walks out from inside to meet the player, says hello
    ///      (Idle -> Laughing -> Idle), then walks back outside.
    ///   4. Control is handed back to the player.
    ///
    /// The scene builder (Tools > Strange Theory > Build Main Scene)
    /// creates the trigger, the camera fade quad and all markers, and wires
    /// the references below. Alice's Animator must contain the states
    /// Idle / WalkStart / Walking / WalkStop / Laughing (the builder's
    /// controller has all of these).
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class CutsceneController : MonoBehaviour
    {
        [Header("References (wired by the scene builder)")]
        public FirstPersonController playerController;
        public Transform playerTransform;
        public Transform playerCameraHolder;
        public Transform npcTransform;
        public Animator npcAnimator;
        public Material fadeMaterial;
        public Transform fadeQuad;
        public Camera fadeCamera;

        [Header("Markers")]
        [Tooltip("Direction pointing out of the front door (wired by the builder). Used by the polling fallback below.")]
        public Vector3 entranceOutward = Vector3.forward;
        public Transform girlStartMarker;
        public Transform meetMarker;
        public Transform doorwayMarker;
        public Transform outsideMarker;

        [Header("Timing")]
        public float introFadeDuration = 3f;
        public float walkSpeed = 1.5f;
        public float turnSpeed = 200f;
        public float idleBeforeLaughDuration = 1.2f;
        public float laughDuration = 2.2f;

        private bool introDone;
        private bool cutsceneStarted;
        private bool cutsceneDone;
        private float npcRootY;

        private void Start()
        {
            ResolveReferences();

            if (playerController != null)
            {
                playerController.controlEnabled = false;
            }

            if (npcTransform != null)
            {
                npcRootY = npcTransform.position.y;
            }

            if (npcAnimator != null)
            {
                npcAnimator.applyRootMotion = false;
                PlayState("Idle", 0f);
            }

            SetFadeAlpha(1f);
            SetFadeVisible(true);

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            Debug.Log("[Strange Theory][Cutscene] Ready — trigger at " + transform.position +
                      ", outward " + GetOutwardFlat() +
                      ", player at " + (playerTransform != null ? playerTransform.position.ToString() : "null") +
                      ". Fade-in starting.");

            StartCoroutine(IntroFadeRoutine());
        }

        // Polling fallback: physics OnTriggerEnter can be unreliable with
        // a CharacterController, so also check every frame whether the
        // player has crossed the doorway plane just inside the door.
        private void Update()
        {
            if (!introDone || cutsceneStarted || cutsceneDone)
            {
                return;
            }

            if (playerTransform == null)
            {
                ResolveReferences();
            }
            if (playerTransform == null)
            {
                return;
            }

            if (HasPlayerCrossedEntrance())
            {
                StartCutscene();
            }
        }

        private bool HasPlayerCrossedEntrance()
        {
            Vector3 outward = GetOutwardFlat();
            Vector3 triggerFlat = new Vector3(transform.position.x, playerTransform.position.y, transform.position.z);
            Vector3 toPlayer = playerTransform.position - triggerFlat;
            toPlayer.y = 0f;

            float alongDoorAxis = Vector3.Dot(toPlayer, outward);
            Vector3 lateralVector = toPlayer - outward * alongDoorAxis;
            lateralVector.y = 0f;
            float lateralDistance = lateralVector.magnitude;

            // Crossed the doorway plane (trigger sits just inside the
            // door) while roughly in line with the doorway.
            if (alongDoorAxis < 0.4f && lateralDistance < 2.6f)
            {
                return true;
            }

            // Reached the meeting area inside the house.
            if (meetMarker != null)
            {
                Vector3 toMeet = playerTransform.position - meetMarker.position;
                toMeet.y = 0f;
                if (toMeet.magnitude < 1.6f)
                {
                    return true;
                }
            }

            return false;
        }

        private Vector3 GetOutwardFlat()
        {
            Vector3 outward = entranceOutward;
            outward.y = 0f;
            if (outward.sqrMagnitude > 0.001f)
            {
                return outward.normalized;
            }

            if (doorwayMarker != null && meetMarker != null)
            {
                outward = doorwayMarker.position - meetMarker.position;
                outward.y = 0f;
                if (outward.sqrMagnitude > 0.001f)
                {
                    return outward.normalized;
                }
            }

            outward = transform.forward;
            outward.y = 0f;
            return outward.sqrMagnitude > 0.001f ? outward.normalized : Vector3.forward;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (cutsceneStarted || cutsceneDone || !introDone)
            {
                return;
            }

            if (!IsPlayer(other))
            {
                return;
            }

            StartCutscene();
        }

        private void StartCutscene()
        {
            cutsceneStarted = true;

            if (playerController != null)
            {
                playerController.controlEnabled = false;
            }

            Debug.Log("[Strange Theory][Cutscene] Player entered the house — Alice is coming to greet you.");
            StartCoroutine(CutsceneRoutine());
        }

        private IEnumerator IntroFadeRoutine()
        {
            float elapsed = 0f;

            while (elapsed < introFadeDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, introFadeDuration));
                float eased = t * t * (3f - 2f * t); // smoothstep: slow on/off ends
                SetFadeAlpha(1f - eased);
                yield return null;
            }

            SetFadeAlpha(0f);
            SetFadeVisible(false);

            introDone = true;

            if (playerController != null && !cutsceneStarted)
            {
                playerController.controlEnabled = true;
            }

            Debug.Log("[Strange Theory][Cutscene] Fade-in complete. Walk into the house to start the greeting cutscene.");
        }

        private IEnumerator CutsceneRoutine()
        {
            if (npcTransform == null)
            {
                EndCutscene();
                yield break;
            }

            npcRootY = npcTransform.position.y;

            // Alice starts inside the house, then comes out to meet you.
            if (girlStartMarker != null)
            {
                MoveNpcTo(girlStartMarker.position);
            }

            yield return StartCoroutine(FaceNpcTowardsPlayer(0.6f));

            PlayState("WalkStart", 0.12f);
            yield return new WaitForSeconds(0.45f);

            yield return StartCoroutine(WalkToMarker(meetMarker, "Walking"));

            PlayState("WalkStop", 0.12f);
            yield return StartCoroutine(HoldCurrentState(0.55f));

            // Greeting: look at you, giggle, settle back to idle.
            yield return StartCoroutine(FaceNpcTowardsPlayer(0.8f));
            PlayState("Idle", 0.15f);
            yield return StartCoroutine(HoldCurrentState(idleBeforeLaughDuration));

            PlayState("Laughing", 0.15f);
            yield return StartCoroutine(HoldCurrentState(laughDuration));

            PlayState("Idle", 0.15f);
            yield return StartCoroutine(HoldCurrentState(0.6f));

            // Then she heads back outside.
            PlayState("WalkStart", 0.12f);
            yield return new WaitForSeconds(0.4f);

            yield return StartCoroutine(WalkToMarker(doorwayMarker, "Walking"));
            yield return StartCoroutine(WalkToMarker(outsideMarker, "Walking"));

            PlayState("WalkStop", 0.12f);
            yield return StartCoroutine(HoldCurrentState(0.5f));

            PlayState("Idle", 0.15f);
            yield return StartCoroutine(FaceNpcTowardsPlayer(0.8f));

            EndCutscene();
        }

        private IEnumerator WalkToMarker(Transform marker, string stateName)
        {
            if (marker == null || npcTransform == null)
            {
                yield break;
            }

            PlayState(stateName, 0.12f);

            Vector3 target = new Vector3(marker.position.x, npcRootY, marker.position.z);

            while (true)
            {
                Vector3 toTarget = target - npcTransform.position;
                toTarget.y = 0f;
                float distance = toTarget.magnitude;
                if (distance < 0.09f)
                {
                    break;
                }

                Quaternion desiredRotation = Quaternion.LookRotation(toTarget.normalized);
                npcTransform.rotation = Quaternion.RotateTowards(
                    npcTransform.rotation, desiredRotation, turnSpeed * Time.deltaTime);

                float speedScale = Mathf.Clamp(distance / 0.7f, 0.35f, 1f);
                float step = Mathf.Min(distance, walkSpeed * speedScale * Time.deltaTime);
                Vector3 newPosition = npcTransform.position + npcTransform.forward * step;
                newPosition.y = npcRootY;
                npcTransform.position = newPosition;

                AimPlayerAtNpc();
                yield return null;
            }

            MoveNpcTo(target);
        }

        private IEnumerator FaceNpcTowardsPlayer(float duration)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                RotateNpcTowardsPlayer(Time.deltaTime);
                AimPlayerAtNpc();
                yield return null;
            }
        }

        private IEnumerator HoldCurrentState(float duration)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                RotateNpcTowardsPlayer(Time.deltaTime);
                AimPlayerAtNpc();
                yield return null;
            }
        }

        private void RotateNpcTowardsPlayer(float deltaTime)
        {
            if (npcTransform == null || playerTransform == null)
            {
                return;
            }

            Vector3 toPlayer = playerTransform.position - npcTransform.position;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude < 0.001f)
            {
                return;
            }

            Quaternion desired = Quaternion.LookRotation(toPlayer.normalized);
            npcTransform.rotation = Quaternion.RotateTowards(
                npcTransform.rotation, desired, turnSpeed * deltaTime);
        }

        // During the cutscene the first-person camera gently turns to
        // keep Alice framed, like a film camera would.
        private void AimPlayerAtNpc()
        {
            if (playerTransform == null || npcTransform == null)
            {
                return;
            }

            Vector3 target = new Vector3(npcTransform.position.x, npcRootY + 1.35f, npcTransform.position.z);

            Vector3 toNpc = target - playerTransform.position;
            toNpc.y = 0f;
            if (toNpc.sqrMagnitude > 0.001f)
            {
                Quaternion desiredYaw = Quaternion.LookRotation(toNpc.normalized);
                playerTransform.rotation = Quaternion.RotateTowards(
                    playerTransform.rotation, desiredYaw, 140f * Time.deltaTime);
            }

            if (playerCameraHolder != null)
            {
                Vector3 cameraPosition = playerCameraHolder.position;
                Vector3 toTarget = target - cameraPosition;
                float horizontalDistance = new Vector2(toTarget.x, toTarget.z).magnitude;
                float desiredPitch = horizontalDistance > 0.001f
                    ? -Mathf.Atan2(toTarget.y, horizontalDistance) * Mathf.Rad2Deg
                    : 0f;
                desiredPitch = Mathf.Clamp(desiredPitch, -80f, 80f);

                float currentPitch = playerCameraHolder.localEulerAngles.x;
                if (currentPitch > 180f)
                {
                    currentPitch -= 360f;
                }

                float newPitch = Mathf.MoveTowardsAngle(currentPitch, desiredPitch, 90f * Time.deltaTime);
                playerCameraHolder.localRotation = Quaternion.Euler(newPitch, 0f, 0f);
            }

            if (playerController != null)
            {
                playerController.SyncLookFromCamera();
            }
        }

        private void EndCutscene()
        {
            cutsceneDone = true;

            if (playerController != null)
            {
                playerController.SyncLookFromCamera();
                playerController.controlEnabled = true;
            }

            Debug.Log("[Strange Theory][Cutscene] Done — she's outside now. Walk around freely: WASD move, mouse look, Shift sprint, Space jump.");
        }

        private void PlayState(string stateName, float crossFadeDuration)
        {
            if (npcAnimator == null || npcAnimator.runtimeAnimatorController == null || string.IsNullOrEmpty(stateName))
            {
                return;
            }

            if (crossFadeDuration > 0.001f)
            {
                npcAnimator.CrossFade(stateName, crossFadeDuration, 0, 0f);
            }
            else
            {
                npcAnimator.Play(stateName, 0, 0f);
            }
        }

        private void MoveNpcTo(Vector3 worldPosition)
        {
            if (npcTransform == null)
            {
                return;
            }

            npcTransform.position = new Vector3(worldPosition.x, npcRootY, worldPosition.z);
        }

        private void SetFadeAlpha(float alpha)
        {
            FitFadeQuadToCamera();

            if (fadeMaterial != null)
            {
                Color color = fadeMaterial.color;
                color.a = Mathf.Clamp01(alpha);
                fadeMaterial.color = color;
            }
        }

        private void SetFadeVisible(bool visible)
        {
            if (fadeQuad != null)
            {
                Renderer fadeRenderer = fadeQuad.GetComponent<Renderer>();
                if (fadeRenderer != null)
                {
                    fadeRenderer.enabled = visible;
                }
            }
        }

        // The fade is a quad parented to the camera. Resize it every call
        // so it always covers the whole frustum at its fixed distance,
        // whatever the aspect ratio / window size.
        private void FitFadeQuadToCamera()
        {
            if (fadeQuad == null || fadeCamera == null)
            {
                return;
            }

            const float distance = 0.35f;
            float height = 2f * distance * Mathf.Tan(fadeCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float width = height * Mathf.Max(0.01f, fadeCamera.aspect);
            fadeQuad.localPosition = new Vector3(0f, 0f, distance);
            fadeQuad.localRotation = Quaternion.identity;
            fadeQuad.localScale = new Vector3(width * 1.05f, height * 1.05f, 1f);
        }

        private bool IsPlayer(Collider other)
        {
            if (other == null)
            {
                return false;
            }

            if (other.GetComponentInParent<FirstPersonController>() != null)
            {
                return true;
            }

            Transform root = other.transform.root;
            return root != null && root.name == "Player";
        }

        private void ResolveReferences()
        {
            if (playerController == null)
            {
                playerController = FindObjectOfType<FirstPersonController>();
            }
            if (playerController != null)
            {
                if (playerTransform == null)
                {
                    playerTransform = playerController.transform;
                }
                if (playerCameraHolder == null)
                {
                    playerCameraHolder = playerController.cameraHolder;
                }
            }

            if (npcTransform != null && npcAnimator == null)
            {
                npcAnimator = npcTransform.GetComponentInChildren<Animator>(true);
            }

            if (fadeCamera == null && playerCameraHolder != null)
            {
                fadeCamera = playerCameraHolder.GetComponent<Camera>();
            }

            if (fadeQuad == null && fadeCamera != null)
            {
                Transform foundQuad = fadeCamera.transform.Find("BlackFadeQuad");
                if (foundQuad != null)
                {
                    fadeQuad = foundQuad;
                }
            }

            if (fadeMaterial == null && fadeQuad != null)
            {
                Renderer quadRenderer = fadeQuad.GetComponent<Renderer>();
                if (quadRenderer != null)
                {
                    fadeMaterial = quadRenderer.sharedMaterial;
                }
            }

        }
    }
}
