using System;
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
    ///      Alice walks out from inside to meet the player, trips and
    ///      falls right in front of you (FallingDown -> FallenIdle),
    ///      gets back up, giggles (Laughing), then walks back outside.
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

        private static readonly int WalkingStateHash = Animator.StringToHash("Walking");

        private bool introDone;
        private bool cutsceneStarted;
        private bool cutsceneDone;
        private float npcRootY;


        /// <summary>
        /// Safety net for scenes saved before the cutscene existed:
        /// if the scene has no CutsceneController, build the whole rig
        /// (fade quad, trigger, markers) at runtime around the existing
        /// Player/Alice/House objects. Called from FirstPersonController.
        /// </summary>
        public static CutsceneController EnsureInstalled(FirstPersonController player)
        {
            if (player == null)
            {
                return null;
            }

            CutsceneController existing = FindObjectOfType<CutsceneController>();
            if (existing != null)
            {
                return existing;
            }

            try
            {
                return InstallRuntimeCutscene(player);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Strange Theory][Cutscene] Runtime cutscene install failed: " + exception.Message);
                return null;
            }
        }

        private static CutsceneController InstallRuntimeCutscene(FirstPersonController player)
        {
            Transform playerTransform = player.transform;
            Transform cameraHolder = player.cameraHolder;
            if (cameraHolder == null && Camera.main != null)
            {
                cameraHolder = Camera.main.transform;
            }

            GameObject npcObject = GameObject.Find("NPC_Girl_Alice");
            NpcGirl girl = npcObject != null ? npcObject.GetComponent<NpcGirl>() : null;
            if (girl == null)
            {
                girl = FindObjectOfType<NpcGirl>();
            }
            if (girl != null)
            {
                npcObject = girl.gameObject;
            }
            if (npcObject == null)
            {
                Debug.LogWarning("[Strange Theory][Cutscene] No Alice/NPC_Girl_Alice found — cannot install cutscene at runtime. Rebuild the scene with Tools > Strange Theory > Build Main Scene.");
                return null;
            }

            Animator animator = npcObject.GetComponentInChildren<Animator>(true);

            // --- locate the front door (same heuristic as the builder) ---
            Transform entry = null;
            Vector3 buildingCentreSum = Vector3.zero;
            int buildingCentreCount = 0;
            Bounds houseBounds = new Bounds(Vector3.zero, Vector3.zero);
            bool hasBounds = false;

            GameObject house = GameObject.Find("House");
            if (house != null)
            {
                hasBounds = TryGetRendererBounds(house, out houseBounds);
                foreach (Transform child in house.GetComponentsInChildren<Transform>(true))
                {
                    if (entry == null && child.name.IndexOf("Main_Entry", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        entry = child;
                    }
                    if (child.name.StartsWith("Main_", StringComparison.OrdinalIgnoreCase))
                    {
                        buildingCentreSum += child.position;
                        buildingCentreCount++;
                    }
                }
            }
            else
            {
                foreach (Transform candidate in FindObjectsOfType<Transform>())
                {
                    if (candidate.name.IndexOf("Main_Entry", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        entry = candidate;
                        break;
                    }
                }
                if (entry != null && entry.root != null)
                {
                    hasBounds = TryGetRendererBounds(entry.root.gameObject, out houseBounds);
                }
            }

            Vector3 entryPosition;
            Vector3 outward;
            if (entry != null)
            {
                entryPosition = entry.position;
                entryPosition.y = 0f;
                Vector3 buildingCentre = buildingCentreCount > 0 ? buildingCentreSum / buildingCentreCount : entryPosition;
                outward = entryPosition - buildingCentre;
                outward.y = 0f;
                if (outward.sqrMagnitude < 0.001f)
                {
                    outward = -playerTransform.forward;
                    outward.y = 0f;
                }
                outward.Normalize();
            }
            else if (hasBounds)
            {
                entryPosition = new Vector3(houseBounds.center.x, 0f, houseBounds.center.z + houseBounds.size.z * 0.5f);
                outward = Vector3.forward;
            }
            else
            {
                // No house found: use the spot a few metres in front of
                // the player as the doorway (player faces the door).
                Vector3 forward = playerTransform.forward;
                forward.y = 0f;
                if (forward.sqrMagnitude < 0.001f)
                {
                    forward = Vector3.forward;
                }
                forward.Normalize();
                entryPosition = playerTransform.position + forward * 3f;
                entryPosition.y = 0f;
                outward = -forward;
            }

            Vector3 side = new Vector3(-outward.z, 0f, outward.x);
            Vector3 girlStart = entryPosition - outward * 4.2f + side * 0.4f;
            Vector3 meet = entryPosition - outward * 1.1f + side * 0.55f;
            Vector3 doorway = entryPosition + outward * 0.2f + side * 0.1f;
            Vector3 outside = entryPosition + outward * 6.0f + side * 1.2f;
            Vector3 triggerCentre = entryPosition - outward * 0.7f;
            triggerCentre.y = 1.1f;
            girlStart.y = 0f;
            meet.y = 0f;
            doorway.y = 0f;
            outside.y = 0f;

            GameObject root = new GameObject("Cutscene (runtime-installed)");
            Transform girlStartMarker = CreateRuntimeMarker("Cutscene_GirlStart_Inside", girlStart, root.transform);
            Transform meetMarker = CreateRuntimeMarker("Cutscene_MeetPoint", meet, root.transform);
            Transform doorwayMarker = CreateRuntimeMarker("Cutscene_Doorway", doorway, root.transform);
            Transform outsideMarker = CreateRuntimeMarker("Cutscene_Outside", outside, root.transform);

            // Fade quad on the camera (no UGUI needed).
            Material fadeMaterial = null;
            Transform fadeQuad = null;
            Camera fadeCamera = cameraHolder != null ? cameraHolder.GetComponent<Camera>() : null;
            Shader fadeShader = Shader.Find("Strange Theory/Black Fade");
            if (fadeShader == null)
            {
                fadeShader = Shader.Find("Unlit/Transparent");
            }
            if (fadeShader == null)
            {
                fadeShader = Shader.Find("Standard");
            }
            if (fadeShader != null && cameraHolder != null)
            {
                fadeMaterial = new Material(fadeShader);
                fadeMaterial.name = "BlackFadeMat (runtime)";
                fadeMaterial.color = new Color(0f, 0f, 0f, 1f);
                fadeMaterial.renderQueue = 3100;

                GameObject quadObject = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quadObject.name = "BlackFadeQuad";
                quadObject.transform.SetParent(cameraHolder, false);
                quadObject.transform.localPosition = new Vector3(0f, 0f, 0.35f);
                quadObject.transform.localRotation = Quaternion.identity;
                quadObject.transform.localScale = new Vector3(10f, 10f, 1f);
                Collider quadCollider = quadObject.GetComponent<Collider>();
                if (quadCollider != null)
                {
                    Destroy(quadCollider);
                }
                MeshRenderer quadRenderer = quadObject.GetComponent<MeshRenderer>();
                if (quadRenderer != null)
                {
                    quadRenderer.sharedMaterial = fadeMaterial;
                    quadRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    quadRenderer.receiveShadows = false;
                }
                fadeQuad = quadObject.transform;
            }

            // Trigger just inside the door.
            GameObject trigger = new GameObject("EntranceCutsceneTrigger");
            trigger.transform.SetParent(root.transform, false);
            trigger.transform.position = triggerCentre;
            Vector3 lookTarget = triggerCentre + outward;
            lookTarget.y = triggerCentre.y;
            if ((lookTarget - trigger.transform.position).sqrMagnitude > 0.001f)
            {
                trigger.transform.LookAt(lookTarget);
            }
            BoxCollider triggerCollider = trigger.AddComponent<BoxCollider>();
            triggerCollider.isTrigger = true;
            triggerCollider.size = new Vector3(4.5f, 3.0f, 3.0f);
            Rigidbody triggerBody = trigger.AddComponent<Rigidbody>();
            triggerBody.isKinematic = true;
            triggerBody.useGravity = false;
            triggerBody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            CutsceneController cutscene = trigger.AddComponent<CutsceneController>();
            cutscene.playerController = player;
            cutscene.playerTransform = playerTransform;
            cutscene.playerCameraHolder = cameraHolder;
            cutscene.npcTransform = npcObject.transform;
            cutscene.npcAnimator = animator;
            cutscene.fadeMaterial = fadeMaterial;
            cutscene.fadeQuad = fadeQuad;
            cutscene.fadeCamera = fadeCamera;
            cutscene.entranceOutward = outward;
            cutscene.girlStartMarker = girlStartMarker;
            cutscene.meetMarker = meetMarker;
            cutscene.doorwayMarker = doorwayMarker;
            cutscene.outsideMarker = outsideMarker;

            // Move Alice to her inside start position, facing the player.
            float npcY = npcObject.transform.position.y;
            npcObject.transform.position = new Vector3(girlStart.x, npcY, girlStart.z);
            Vector3 faceTarget = new Vector3(playerTransform.position.x, npcY, playerTransform.position.z);
            if ((faceTarget - npcObject.transform.position).sqrMagnitude > 0.001f)
            {
                npcObject.transform.LookAt(faceTarget);
            }

            Debug.LogWarning("[Strange Theory][Cutscene] This scene was saved before cutscene support, so the cutscene was installed at runtime. For the permanent version, run Tools > Strange Theory > Build Main Scene once.");
            return cutscene;
        }

        private static Transform CreateRuntimeMarker(string markerName, Vector3 worldPosition, Transform parent)
        {
            GameObject marker = new GameObject(markerName);
            marker.transform.SetParent(parent, false);
            marker.transform.position = worldPosition;
            return marker.transform;
        }

        private static bool TryGetRendererBounds(GameObject root, out Bounds bounds)
        {
            bool initialized = false;
            bounds = new Bounds(Vector3.zero, Vector3.zero);
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null)
                {
                    continue;
                }
                if (!initialized)
                {
                    bounds = renderer.bounds;
                    initialized = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }
            return initialized;
        }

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
            if (alongDoorAxis < 0.5f && lateralDistance < 3.2f)
            {
                return true;
            }

            // Reached the meeting area inside the house.
            if (meetMarker != null)
            {
                Vector3 toMeet = playerTransform.position - meetMarker.position;
                toMeet.y = 0f;
                if (toMeet.magnitude < 2.0f)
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

            // She trips right in front of you and goes down. Root motion
            // is off, so the fall clip alone would leave her rotating at
            // standing height (floating) — lower her rig with the fall,
            // then raise it back as she gets up.
            float standingY = npcRootY;
            float fallenY = standingY - 0.68f;
            PlayState("FallingDown", 0.12f);
            yield return StartCoroutine(HoldFallen(1.4f, fallenY));

            PlayState("FallenIdle", 0.2f);
            yield return StartCoroutine(HoldFallen(2.0f, fallenY));

            // ...and gets back up, a little embarrassed.
            PlayState("Idle", 0.3f);
            yield return StartCoroutine(RiseToStanding(standingY));

            // Greeting: look at you, giggle at herself, settle back to idle.
            yield return StartCoroutine(FaceNpcTowardsPlayer(0.7f));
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

            // Don't re-CrossFade to Walking at every waypoint segment
            // (that resets the stride); only start it if not already in it.
            if (!IsInState(stateName))
            {
                PlayState(stateName, 0.12f);
            }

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

                // Safeguard: if the walk clip still ends up non-looping,
                // its normalized time runs past 1 and the pose freezes.
                // Restart it at the loop point so her legs keep moving.
                if (npcAnimator != null && stateName == "Walking")
                {
                    AnimatorStateInfo currentInfo = npcAnimator.GetCurrentAnimatorStateInfo(0);
                    if (currentInfo.shortNameHash == WalkingStateHash && currentInfo.normalizedTime > 1.05f)
                    {
                        float loopPoint = currentInfo.normalizedTime - Mathf.Floor(currentInfo.normalizedTime);
                        npcAnimator.Play("Walking", 0, loopPoint);
                    }
                }

                AimPlayerAtNpc();
                yield return null;
            }

            MoveNpcTo(target);
        }

        private bool IsInState(string stateName)
        {
            if (npcAnimator == null || npcAnimator.runtimeAnimatorController == null)
            {
                return false;
            }

            int hash = Animator.StringToHash(stateName);
            if (npcAnimator.IsInTransition(0))
            {
                return npcAnimator.GetNextAnimatorStateInfo(0).shortNameHash == hash;
            }
            return npcAnimator.GetCurrentAnimatorStateInfo(0).shortNameHash == hash;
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

        // While she's falling / on the floor: ease her rig down to the
        // fallen height (so she lands on the ground instead of floating
        // at standing height), keep the camera aimed at her, and don't
        // rotate her yaw (she'd spin around while lying down).
        private IEnumerator HoldFallen(float duration, float endY)
        {
            if (npcTransform == null)
            {
                yield break;
            }

            float startY = npcTransform.position.y;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, duration));
                float eased = t * t * (3f - 2f * t);
                Vector3 position = npcTransform.position;
                position.y = Mathf.Lerp(startY, endY, eased);
                npcTransform.position = position;
                AimPlayerAtNpc(0.4f);
                yield return null;
            }
        }

        // Getting up: raise the rig back to standing height while the
        // Idle crossfade plays, camera following her up.
        private IEnumerator RiseToStanding(float standingY)
        {
            if (npcTransform == null)
            {
                yield break;
            }

            const float duration = 0.45f;
            float startY = npcTransform.position.y;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float eased = t * t * (3f - 2f * t);
                Vector3 position = npcTransform.position;
                position.y = Mathf.Lerp(startY, standingY, eased);
                npcTransform.position = position;
                AimPlayerAtNpc(Mathf.Lerp(0.4f, 1.35f, eased));
                yield return null;
            }

            Vector3 finalPosition = npcTransform.position;
            finalPosition.y = standingY;
            npcTransform.position = finalPosition;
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
        private void AimPlayerAtNpc(float targetHeight = 1.35f)
        {
            if (playerTransform == null || npcTransform == null)
            {
                return;
            }

            Vector3 target = new Vector3(npcTransform.position.x, npcRootY + targetHeight, npcTransform.position.z);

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
