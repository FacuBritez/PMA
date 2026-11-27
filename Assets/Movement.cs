using UnityEngine;

public class Movement : MonoBehaviour
{
    public float speed = 2f;

    [Header("Rotacion opciones")]
    public float amplitudRotacion = 10f;
    public float velocidadRotacion = 5f;
    [Tooltip("Velocidad de giro en el eje Y al tocar un límite (grados/seg). 0 = giro instantáneo.")]
    public float velocidadGiroY = 360f;
    [Tooltip("Marcá true si el sprite original mira hacia la derecha.")]
    public bool spriteMiraDerecha = true;

    private bool movingRight = true;
    private SpriteRenderer sr;
    private float targetYRot;
    private float currentYRot;

    [Header("Limites pantalla")]
    public float limitePantalla = 20f;
    private float leftLimit;
    private float rightLimit;

    [Header("Centro del plano")]
    public Vector2 centro = Vector2.zero;

    [Header("Direccion inicial (0 = aleatoria, 1 = derecha, -1 = izquierda)")]
    public int direccionInicial = 0;

    [Header("Movimiento vertical")]
    public float amplitudVertical = 0.5f;
    public float velocidadVertical = 1f;
    private float baseY;
    private float tiempoOffset;
    public float limiteVertical = 3f;

    void Start()
    {
        leftLimit = centro.x - limitePantalla;
        rightLimit = centro.x + limitePantalla;
        sr = GetComponent<SpriteRenderer>();
        if (sr != null)
            sr.flipX = false;

        // Mantener escala positiva; la orientación horizontal la maneja la rotación en Y.
        Vector3 escala = transform.localScale;
        transform.localScale = new Vector3(Mathf.Abs(escala.x), Mathf.Abs(escala.y), Mathf.Abs(escala.z));

        if (direccionInicial > 0)
        {
            movingRight = true;
            baseY = ClampedBaseY(transform.position.y);
        }
        else if (direccionInicial < 0)
        {
            movingRight = false;
            baseY = ClampedBaseY(transform.position.y);
        }
        else if (transform.position != Vector3.zero || centro != Vector2.zero)
        {
            baseY = ClampedBaseY(transform.position.y);
            movingRight = Random.value > 0.5f;
        }
        else
        {
            baseY = centro.y + Random.Range(-GetRangoVertical(), GetRangoVertical());
            transform.position = new Vector3(leftLimit, baseY, 0f);
            movingRight = true;
        }

        targetYRot = GetTargetYAngle(movingRight);
        currentYRot = targetYRot;
        transform.rotation = Quaternion.Euler(0f, currentYRot, 0f);

        tiempoOffset = Random.Range(0f, Mathf.PI * 2f);
    }

    void Update()
    {
        // Movimiento horizontal en espacio mundo para que no lo afecte la rotación en Y/Z
        if (movingRight)
        {
            transform.Translate(Vector3.right * speed * Time.deltaTime, Space.World);
            if (transform.position.x >= rightLimit)
            {
                transform.position = new Vector3(rightLimit, transform.position.y, transform.position.z);
                movingRight = false;
                targetYRot = GetTargetYAngle(false);
                ElegirNuevaAlturaBase();
            }
        }
        else
        {
            transform.Translate(Vector3.left * speed * Time.deltaTime, Space.World);
            if (transform.position.x <= leftLimit)
            {
                transform.position = new Vector3(leftLimit, transform.position.y, transform.position.z);
                movingRight = true;
                targetYRot = GetTargetYAngle(true);
                ElegirNuevaAlturaBase();
            }
        }

        // Giro en Y al tocar los límites + balanceo suave en Z
        if (velocidadGiroY > 0f)
            currentYRot = Mathf.MoveTowardsAngle(currentYRot, targetYRot, velocidadGiroY * Time.deltaTime);
        else
            currentYRot = targetYRot;

        float anguloZ = Mathf.Sin(Time.time * velocidadRotacion) * amplitudRotacion;
        transform.rotation = Quaternion.Euler(0f, currentYRot, anguloZ);

        // Movimiento vertical suave dentro de los límites del plano
        float ampY = Mathf.Min(amplitudVertical, limiteVertical);
        float newY = baseY + Mathf.Sin(Time.time * velocidadVertical + tiempoOffset) * ampY;
        transform.position = new Vector3(transform.position.x, newY, transform.position.z);
    }

    float GetTargetYAngle(bool goingRight)
    {
        if (spriteMiraDerecha)
            return goingRight ? 0f : 180f;

        return goingRight ? 180f : 0f;
    }

    float GetRangoVertical()
    {
        return Mathf.Max(0f, limiteVertical - amplitudVertical);
    }

    float ClampedBaseY(float y)
    {
        float rangoY = GetRangoVertical();
        return Mathf.Clamp(y, centro.y - rangoY, centro.y + rangoY);
    }

    void ElegirNuevaAlturaBase()
    {
        float rangoY = GetRangoVertical();
        baseY = centro.y + Random.Range(-rangoY, rangoY);
        tiempoOffset = Random.Range(0f, Mathf.PI * 2f);
    }
}
