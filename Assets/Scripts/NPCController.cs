using UnityEngine;

/// <summary>
/// Placeholder for the girl NPC.
///
/// RIGHT NOW she is a static model placed by the SceneBuilder.
/// Later we will:
///   - rig her (add a skeleton) so the FBX animations can drive her
///   - add a real animation controller (Idle / Walk / Sit / Talk)
///   - add interaction (walk up + press E to talk, etc.)
///
/// The "facePlayer" toggle below is OFF by default because you asked
/// for no animation yet. Turn it on later for a bit of life.
/// </summary>
public class NPCController : MonoBehaviour
{
    [Header("Optional")]
    [Tooltip("If true, she slowly turns to face you when you get close. Off for now.")]
    public bool facePlayer = false;

    [Tooltip("Distance at which she starts facing you.")]
    public float noticeRange = 4f;

    private Transform player;

    void Update()
    {
        if (!facePlayer) return;

        if (player == null)
        {
            var cam = Camera.main;
            if (cam != null) player = cam.transform;
        }

        if (player == null) return;

        float dist = Vector3.Distance(transform.position, player.position);
        if (dist < noticeRange)
        {
            // Only rotate around Y so she stays upright.
            Vector3 dir = player.position - transform.position;
            dir.y = 0f;
            if (dir != Vector3.zero)
                transform.rotation = Quaternion.Slerp(
                    transform.rotation,
                    Quaternion.LookRotation(dir),
                    Time.deltaTime * 2f);
        }
    }
}
