using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(Collider2D))]
public class PlayerMovement : Player
{
    public GameObject bullet;
    public Rigidbody2D rb;

    [Header("Turning")]
    [SerializeField] private Transform bodyPivot;
    [SerializeField] private Vector3 pivotOffset;

    public void Start()
    {
        rb = GetComponent<Rigidbody2D>();

        Collider2D bodyCollider = GetComponent<Collider2D>();
        if (bodyCollider != null)
            bodyCollider.isTrigger = false;

        rb.bodyType = RigidbodyType2D.Dynamic;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        rb.constraints = RigidbodyConstraints2D.FreezeRotation;

        if (bodyPivot == null)
            bodyPivot = transform;

        bodyPivot.localPosition = pivotOffset;
    }

    public void Update()
    {
        if (Time.timeScale == 0f) return;

        Aim();
    }

    private void Aim()
    {
        Vector3 mousePosition = Camera.main.ScreenToWorldPoint(Input.mousePosition);
        mousePosition.z = bodyPivot.position.z;

        Vector3 direction = mousePosition - bodyPivot.position;
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

        bodyPivot.rotation = Quaternion.Euler(0f, 0f, angle - 90f);
    }

    public void FixedUpdate()
    {
        if (Time.timeScale == 0f) return;

        PlayerManagement pm = PlayerManagement.Instance;
        if (pm == null || pm.IsDead)
        {
            rb.linearVelocity = Vector2.zero;
            return;
        }

        float horizontal = Input.GetAxis("Horizontal");
        float vertical = Input.GetAxis("Vertical");

        rb.linearVelocity = new Vector2(horizontal, vertical)
            * (pm.speed * pm.speedMultiplier);
    }

    private void OnTriggerEnter2D(Collider2D col)
    {
        Player player = col.GetComponent<Player>();

        if (player != null)
        {
        }
    }
}

