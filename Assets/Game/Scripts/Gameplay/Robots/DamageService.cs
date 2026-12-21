using RAV.Scripts.Networking.Lobby;

namespace RAV.Scripts.Gameplay.Robots
{
    public static class DamageService
    {
        public static float AppliedDamage(float remainingHp, float shotDamage)
        {
            return remainingHp > 0f && shotDamage > 0f ? UnityEngine.Mathf.Min(remainingHp, shotDamage) : 0f;
        }

        public static void ApplyVehicleShotDamage(VehicleRoot attackerRoot, VehicleRoot targetRoot, VehicleHealth targetHealth, float damage)
        {
            if (!targetHealth || !targetHealth.IsServerInitialized || targetHealth.IsDead || !(damage > 0f))
            {
                return;
            }
            damage = AppliedDamage(targetHealth.Current, damage);
            bool willKill = targetHealth.Current > 0f && damage >= targetHealth.Current;

            if (GameplaySpawner.In != null)
            {
                GameplaySpawner.In.RecordHitStats(attackerRoot, targetRoot, damage, willKill);
            }

            targetHealth.ServerApplyDamage(damage, attackerRoot);
        }
    }
}
