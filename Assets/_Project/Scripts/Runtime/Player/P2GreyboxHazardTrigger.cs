using UnityEngine;

namespace ChubbyWhale.Player
{
    /// <summary>
    /// Simple trigger collider used in P2 greybox testing to verify hazard slowdowns and overhead clearance.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public sealed class P2GreyboxHazardTrigger : MonoBehaviour
    {
        [SerializeField] private string hazardKind = "greybox_hazard";
        [SerializeField] private bool awardNearMissOnSafePass = true;

        private int _enteredHitSerial = -1;

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (!other.TryGetComponent(out PlayerController player)) return;

            if (awardNearMissOnSafePass && hazardKind == "nearmiss_gate")
            {
                _enteredHitSerial = player.HitSerial;
                return;
            }

            player.TakeHit(hazardKind);
        }

        private void OnTriggerExit2D(Collider2D other)
        {
            if (!awardNearMissOnSafePass || hazardKind != "nearmiss_gate") return;
            if (!other.TryGetComponent(out PlayerController player)) return;

            if (player.HitSerial == _enteredHitSerial)
            {
                player.AwardNearMiss();
            }
        }
    }
}
