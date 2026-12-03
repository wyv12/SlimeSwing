using UnityEngine;

public class SlimeController : MonoBehaviour
{
    private const float WalkSpeed = 6.2f;
    private const float GroundAcceleration = 34f;
    private const float SwingPump = 18f;
    private const float GrappleReach = 13.5f;
    private const float CursorSnap = 1.75f;
    private const float SwingRamSpeed = 3.2f;
    private const float MaxMoveSpeed = 15f;
    private const float MinArenaX = -11.1f;
    private const float MaxArenaX = 11.1f;
    private const float MinArenaY = -4.78f;
    private const float MaxArenaY = 6.1f;

    private GameBootstrap game;
    private Rigidbody2D body;
    private DistanceJoint2D tendrilJoint;
    private LineRenderer tendrilLine;
    private GrappleAnchor latchedAnchor;
    private Vector2 movementInput;
    private Vector2 previousFixedVelocity;
    private readonly RaycastHit2D[] sweepHits = new RaycastHit2D[8];
    private ContactFilter2D solidContactFilter;
    private Vector2 facingDirection = Vector2.right;
    private bool controllable;
    private SpriteRenderer slimeRenderer;
    private Transform slimeVisual;
    private Color slimeBaseColor = new Color(0.4f, 0.9f, 0.43f);
    private float invulnerableTimer;
    private float hurtFlashTimer;
    private float damageAnimationTimer;
    private Vector2 damageDirection = Vector2.right;

    public bool IsInvulnerable { get { return invulnerableTimer > 0f; } }

    public void Configure(GameBootstrap owner, Rigidbody2D rigidbody)
    {
        game = owner;
        body = rigidbody;
        if (body != null)
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        solidContactFilter = new ContactFilter2D();
        solidContactFilter.useTriggers = false;
        solidContactFilter.SetLayerMask(Physics2D.DefaultRaycastLayers);
        slimeVisual = transform.Find("Slime body");
        slimeRenderer = slimeVisual != null ? slimeVisual.GetComponent<SpriteRenderer>() : null;
        if (slimeRenderer != null)
            slimeBaseColor = slimeRenderer.color;

        tendrilJoint = gameObject.AddComponent<DistanceJoint2D>();
        tendrilJoint.autoConfigureConnectedAnchor = false;
        tendrilJoint.autoConfigureDistance = false;
        tendrilJoint.maxDistanceOnly = false;
        tendrilJoint.enableCollision = false;
        tendrilJoint.enabled = false;

        GameObject lineObject = new GameObject("Grappling tendril");
        lineObject.transform.SetParent(transform, false);
        tendrilLine = lineObject.AddComponent<LineRenderer>();
        tendrilLine.useWorldSpace = true;
        tendrilLine.positionCount = 2;
        tendrilLine.startWidth = 0.09f;
        tendrilLine.endWidth = 0.045f;
        tendrilLine.startColor = new Color(0.72f, 1f, 0.56f);
        tendrilLine.endColor = new Color(0.28f, 0.78f, 0.42f);
        tendrilLine.numCapVertices = 3;
        tendrilLine.sortingOrder = 20;
        tendrilLine.material = new Material(Shader.Find("Sprites/Default"));
        tendrilLine.enabled = false;
    }

    public void SetControllable(bool value)
    {
        controllable = value;
        if (!value)
        {
            movementInput = Vector2.zero;
            if (body != null)
                body.linearVelocity = Vector2.zero;
            Detach();
        }
    }

    public void SetPhysicsActive(bool value)
    {
        if (body != null)
            body.simulated = value;
    }

    public void SetInvulnerable(float seconds)
    {
        invulnerableTimer = Mathf.Max(invulnerableTimer, seconds);
    }

    public void ShowHurtFlash(float seconds)
    {
        hurtFlashTimer = Mathf.Max(hurtFlashTimer, seconds);
    }

    public void PlayDamageReaction(Vector2 hitFrom)
    {
        if (body == null)
            return;

        Vector2 away = body.position - hitFrom;
        if (away.sqrMagnitude < 0.01f)
            away = facingDirection;
        if (away.y < 0.25f)
            away.y = 0.25f;

        damageDirection = away.normalized;
        damageAnimationTimer = 0.28f;
        ShowHurtFlash(0.34f);
        Detach();
        body.linearVelocity = new Vector2(damageDirection.x * 3.4f, Mathf.Max(body.linearVelocity.y, 0f) + 1.7f);
    }

    public void ReturnAfterFall(Vector2 safePosition)
    {
        Detach();
        if (body != null)
        {
            body.position = safePosition;
            body.linearVelocity = Vector2.zero;
        }
        transform.position = safePosition;
    }

    private void Update()
    {
        if (invulnerableTimer > 0f)
            invulnerableTimer = Mathf.Max(0f, invulnerableTimer - Time.deltaTime);
        if (hurtFlashTimer > 0f)
            hurtFlashTimer = Mathf.Max(0f, hurtFlashTimer - Time.deltaTime);
        if (damageAnimationTimer > 0f)
            damageAnimationTimer = Mathf.Max(0f, damageAnimationTimer - Time.deltaTime);
        if (!controllable || game == null || !game.IsPlaying)
        {
            movementInput = Vector2.zero;
            UpdateTendrilVisual();
            UpdateSlimeVisual();
            return;
        }

        movementInput = Vector2.zero;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow))
            movementInput.x -= 1f;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow))
            movementInput.x += 1f;
        movementInput = Vector2.ClampMagnitude(movementInput, 1f);

        if (movementInput.x < -0.1f)
            facingDirection = Vector2.left;
        else if (movementInput.x > 0.1f)
            facingDirection = Vector2.right;

        if (Input.GetMouseButtonDown(0))
            TryLatchToAimedKnot();
        if (Input.GetMouseButtonUp(0))
            Detach();

        if (Input.GetKeyDown(KeyCode.Space))
            TryLatchToNearestKnot();
        if (Input.GetKeyUp(KeyCode.Space))
            Detach();

        UpdateTendrilVisual();
        UpdateSlimeVisual();
    }

    private void FixedUpdate()
    {
        if (body == null || !controllable || game == null || !game.IsPlaying)
            return;

        previousFixedVelocity = body.linearVelocity;

        if (latchedAnchor != null)
        {
            if (movementInput.sqrMagnitude > 0.01f)
                body.AddForce(movementInput * SwingPump, ForceMode2D.Force);
            CheckSwingImpact();
        }
        else
        {
            Vector2 velocity = body.linearVelocity;
            velocity.x = Mathf.MoveTowards(velocity.x, movementInput.x * WalkSpeed, GroundAcceleration * Time.fixedDeltaTime);
            body.linearVelocity = velocity;
        }

        KeepMotionInsideSolids();
        KeepPlayerInsideArena();
    }

    private void KeepMotionInsideSolids()
    {
        Vector2 velocity = body.linearVelocity;
        float speed = velocity.magnitude;
        if (speed > MaxMoveSpeed)
        {
            velocity = velocity * (MaxMoveSpeed / speed);
            body.linearVelocity = velocity;
            speed = MaxMoveSpeed;
        }

        if (speed < 0.15f)
            return;

        float castDistance = speed * Time.fixedDeltaTime + 0.025f;
        int hitCount = body.Cast(velocity.normalized, solidContactFilter, sweepHits, castDistance);
        float nearestDistance = float.PositiveInfinity;
        Vector2 nearestNormal = Vector2.zero;
        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit2D hit = sweepHits[i];
            if (hit.collider == null || hit.distance >= nearestDistance)
                continue;

            nearestDistance = hit.distance;
            nearestNormal = hit.normal;
        }

        if (nearestDistance <= castDistance)
        {
            float intoSolid = Vector2.Dot(velocity, nearestNormal);
            if (intoSolid < 0f)
                body.linearVelocity = velocity - nearestNormal * intoSolid;
        }
    }

    private void KeepPlayerInsideArena()
    {
        Vector2 position = body.position;
        Vector2 clamped = new Vector2(
            Mathf.Clamp(position.x, MinArenaX, MaxArenaX),
            Mathf.Clamp(position.y, MinArenaY, MaxArenaY));

        Vector2 velocity = body.linearVelocity;
        if (position.x <= MinArenaX && velocity.x < 0f || position.x >= MaxArenaX && velocity.x > 0f)
            velocity.x = 0f;
        if (position.y <= MinArenaY && velocity.y < 0f || position.y >= MaxArenaY && velocity.y > 0f)
            velocity.y = 0f;

        if (clamped != position)
            body.position = clamped;
        if (velocity != body.linearVelocity)
            body.linearVelocity = velocity;
    }

    private void CheckSwingImpact()
    {
        if (latchedAnchor == null || body.linearVelocity.magnitude < SwingRamSpeed)
            return;

        Collider2D[] overlaps = Physics2D.OverlapCircleAll(body.position, 0.92f);
        for (int i = 0; i < overlaps.Length; i++)
        {
            TurretEnemy turret = overlaps[i] != null ? overlaps[i].GetComponentInParent<TurretEnemy>() : null;
            if (turret != null && turret.IsAlive)
            {
                DestroyTurretWithRam(turret);
                return;
            }
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        TurretEnemy turret = other != null ? other.GetComponentInParent<TurretEnemy>() : null;
        if (turret != null)
            HandleTurretContact(turret);
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        TurretEnemy turret = other != null ? other.GetComponentInParent<TurretEnemy>() : null;
        if (turret != null && turret.IsAlive)
            HandleTurretContact(turret);
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        TurretEnemy turret = collision.collider != null ? collision.collider.GetComponentInParent<TurretEnemy>() : null;
        if (turret == null && collision.otherCollider != null)
            turret = collision.otherCollider.GetComponentInParent<TurretEnemy>();
        if (turret != null)
            HandleTurretContact(turret);
    }

    private void OnCollisionStay2D(Collision2D collision)
    {
        TurretEnemy turret = collision.collider != null ? collision.collider.GetComponentInParent<TurretEnemy>() : null;
        if (turret != null && latchedAnchor != null && body.linearVelocity.magnitude >= SwingRamSpeed && turret.IsAlive)
            DestroyTurretWithRam(turret);
    }

    private void HandleTurretContact(TurretEnemy turret)
    {
        if (turret == null || !turret.IsAlive || game == null || !game.IsPlaying)
            return;

        bool fastGrappleRam = latchedAnchor != null &&
            Mathf.Max(previousFixedVelocity.magnitude, body != null ? body.linearVelocity.magnitude : 0f) >= SwingRamSpeed;

        if (fastGrappleRam)
            DestroyTurretWithRam(turret);
        else
            game.PlayerHit(turret.transform.position);
    }

    private void DestroyTurretWithRam(TurretEnemy turret)
    {
        if (turret == null || !turret.IsAlive)
            return;

        Vector2 away = body.position - (Vector2)turret.transform.position;
        if (away.sqrMagnitude < 0.01f)
            away = -previousFixedVelocity;
        Detach();
        turret.DestroyFromImpact();
        body.linearVelocity = away.normalized * 4.2f;
    }

    private void TryLatchToAimedKnot()
    {
        Camera camera = Camera.main;
        if (camera == null || body == null)
            return;

        Vector3 mousePosition = Input.mousePosition;
        Vector3 mouseWorld3 = camera.ScreenToWorldPoint(new Vector3(mousePosition.x, mousePosition.y, -camera.transform.position.z));
        Vector2 mouseWorld = mouseWorld3;
        GrappleAnchor[] anchors = FindObjectsByType<GrappleAnchor>();
        GrappleAnchor best = null;
        float bestCursorDistance = CursorSnap;

        for (int i = 0; i < anchors.Length; i++)
        {
            if (anchors[i] == null)
                continue;

            float reach = Vector2.Distance(body.position, anchors[i].transform.position);
            if (reach > GrappleReach)
                continue;

            float cursorDistance = Vector2.Distance(mouseWorld, anchors[i].transform.position);
            if (cursorDistance < bestCursorDistance)
            {
                bestCursorDistance = cursorDistance;
                best = anchors[i];
            }
        }

        if (best == null)
            return;

        LatchToKnot(best);
    }

    private void TryLatchToNearestKnot()
    {
        if (body == null || tendrilJoint == null || tendrilJoint.enabled)
            return;

        GrappleAnchor[] anchors = FindObjectsByType<GrappleAnchor>();
        GrappleAnchor best = null;
        float closestDistance = GrappleReach;
        for (int i = 0; i < anchors.Length; i++)
        {
            if (anchors[i] == null)
                continue;

            float distance = Vector2.Distance(body.position, anchors[i].transform.position);
            if (distance < closestDistance)
            {
                closestDistance = distance;
                best = anchors[i];
            }
        }

        LatchToKnot(best);
    }

    private void LatchToKnot(GrappleAnchor anchor)
    {
        if (anchor == null || tendrilJoint == null || tendrilJoint.enabled)
            return;

        latchedAnchor = anchor;
        tendrilJoint.connectedBody = null;
        tendrilJoint.connectedAnchor = anchor.transform.position;
        tendrilJoint.distance = Mathf.Max(2f, Vector2.Distance(body.position, anchor.transform.position) * 0.88f);
        tendrilJoint.enabled = true;
        game.PlaySoundEffect(GameBootstrap.SoundCue.Grapple);
    }

    private void UpdateTendrilVisual()
    {
        if (tendrilLine == null)
            return;

        if (latchedAnchor != null && tendrilJoint != null && tendrilJoint.enabled)
        {
            tendrilLine.startColor = new Color(0.72f, 1f, 0.56f);
            tendrilLine.endColor = new Color(0.28f, 0.78f, 0.42f);
            tendrilLine.SetPosition(0, latchedAnchor.transform.position);
            tendrilLine.SetPosition(1, transform.position + Vector3.up * 0.15f);
            tendrilLine.enabled = true;
        }
        else
        {
            tendrilLine.enabled = false;
        }
    }

    private void UpdateSlimeVisual()
    {
        if (slimeRenderer == null)
            return;

        if (game == null || !game.IsPlaying)
        {
            slimeRenderer.color = slimeBaseColor;
            if (slimeVisual != null)
            {
                slimeVisual.localScale = new Vector3(0.95f, 0.82f, 1f);
                slimeVisual.localRotation = Quaternion.identity;
            }
            return;
        }

        if (hurtFlashTimer > 0f)
            slimeRenderer.color = new Color(1f, 0.28f, 0.2f);
        else if (invulnerableTimer > 0f && Mathf.FloorToInt(Time.unscaledTime * 14f) % 2 == 0)
            slimeRenderer.color = Color.white;
        else
            slimeRenderer.color = slimeBaseColor;

        if (slimeVisual != null && body != null)
        {
            float squash = Mathf.Clamp01(Mathf.Abs(body.linearVelocity.x) / WalkSpeed);
            float damagePulse = damageAnimationTimer <= 0f ? 0f : Mathf.Sin((1f - damageAnimationTimer / 0.28f) * Mathf.PI);
            slimeVisual.localScale = new Vector3(0.95f + squash * 0.07f + damagePulse * 0.16f,
                0.82f - squash * 0.05f - damagePulse * 0.13f, 1f);
            slimeVisual.localRotation = Quaternion.Euler(0f, 0f, -damageDirection.x * damagePulse * 14f);
        }
    }

    private void Detach()
    {
        latchedAnchor = null;
        if (tendrilJoint != null)
            tendrilJoint.enabled = false;
    }

}
