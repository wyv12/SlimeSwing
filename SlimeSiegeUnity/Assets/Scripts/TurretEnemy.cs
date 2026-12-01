using UnityEngine;

public class TurretEnemy : MonoBehaviour
{
    private const float SightRange = 32f;

    private GameBootstrap game;
    private Transform barrelPivot;
    private Transform target;
    private float fireCooldown;
    private bool destroyed;

    public bool IsAlive { get { return !destroyed; } }

    public void Configure(GameBootstrap owner, Transform pivot)
    {
        game = owner;
        barrelPivot = pivot;
        target = game.PlayerTransform;
        fireCooldown = Random.Range(0.8f, 1.4f);
    }

    private void Update()
    {
        if (destroyed || game == null || !game.IsPlaying)
            return;

        if (target == null)
            target = game.PlayerTransform;
        if (target == null || barrelPivot == null)
            return;

        Vector2 direction = (Vector2)target.position - (Vector2)transform.position;
        if (direction.sqrMagnitude < 0.01f)
            return;

        direction.Normalize();
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        barrelPivot.rotation = Quaternion.Euler(0f, 0f, angle);

        if (!CanSeePlayer())
            return;

        fireCooldown -= Time.deltaTime;
        if (fireCooldown <= 0f)
        {
            game.FireTurretBolt((Vector2)barrelPivot.position + direction * 0.7f, direction);
            fireCooldown = Random.Range(1.7f, 2.4f);
        }
    }

    public bool CanSeePlayer()
    {
        if (destroyed || game == null || !game.IsPlaying)
            return false;

        if (target == null)
            target = game.PlayerTransform;
        if (target == null)
            return false;

        Vector2 origin = barrelPivot != null ? (Vector2)barrelPivot.position : (Vector2)transform.position;
        Vector2 destination = (Vector2)target.position + Vector2.up * 0.08f;
        Vector2 toPlayer = destination - origin;
        float distance = toPlayer.magnitude;
        if (distance <= 0.01f || distance > SightRange)
            return false;

        RaycastHit2D[] hits = Physics2D.LinecastAll(origin, destination);
        float playerHitDistance = float.PositiveInfinity;
        float obstructionDistance = float.PositiveInfinity;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider2D hit = hits[i].collider;
            if (hit == null)
                continue;

            if (hit.GetComponentInParent<SlimeController>() != null)
            {
                playerHitDistance = Mathf.Min(playerHitDistance, hits[i].distance);
                continue;
            }

            if (hit.isTrigger || hit.GetComponentInParent<TurretEnemy>() == this ||
                hit.GetComponentInParent<GrappleAnchor>() != null)
                continue;

            obstructionDistance = Mathf.Min(obstructionDistance, hits[i].distance);
        }

        bool clearBeforeSlime = playerHitDistance <= obstructionDistance || float.IsPositiveInfinity(playerHitDistance);
        return clearBeforeSlime && obstructionDistance >= distance - 0.05f;
    }

    public void DestroyFromImpact()
    {
        if (destroyed)
            return;

        destroyed = true;
        if (game != null)
            game.TurretDestroyed(transform.position);
        Destroy(gameObject);
    }
}
