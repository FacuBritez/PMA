using UnityEngine;
using System.IO;
using System.Collections.Generic;

public class FileWatcherAnchoNUEVO : MonoBehaviour
{
    [Header("Carpeta de imágenes")]
    public string watchFolder = "Assets/WatchedImages";

    [Header("Shaders (arrastrar desde el proyecto)")]
    [Tooltip("Shader de onda + keying (uno solo hace ambos efectos).")]
    public Shader shaderOndulacion;

    [Header("Ondulación")]
    public float waveSpeed = 6f;
    public float waveFreq = 3f;
    [Tooltip("Amplitud en unidades de MUNDO (se compensa por escala automáticamente).")]
    public float waveAmp = 0.15f;
    [Range(0f, 0.9f)]
    public float waveRandomVariation = 0.25f;

    [Header("Keying (eliminar blanco)")]
    [Range(0f, 1f)] public float cutoffThreshold = 0.459f;
    [Range(0.001f, 0.5f)] public float feather = 0.169f;

    [Header("Planos de spawn")]
    [Tooltip("Arrastrá acá los 4 planos donde aparecerán los peces (ordenados del primero/más grande al último/más chico).")]
    public List<Renderer> planosSpawn = new List<Renderer>();
    [Tooltip("Si está activo, ordena automáticamente los planos del más cercano a cámara (menor Z, más grande) al más lejano.")]
    public bool ordenarPlanosPorZ = false;
    [Tooltip("Si está activo, reparte los spawns pasando por todos los planos antes de repetir.")]
    public bool distribucionEquitativa = true;

    [Header("Tamaño de spawn (Plano 1 = base, siguientes más pequeños)")]
    [Tooltip("Tamaño mínimo en el primer plano (el más cercano/grande).")]
    public float tamañoMin = 0.5f;
    [Tooltip("Tamaño máximo en el primer plano (el más cercano/grande).")]
    public float tamañoMax = 2f;
    [Tooltip("Factor de reducción proporcional cuando no hay un multiplicador explícito para el plano.")]
    [Range(0.1f, 1f)]
    public float reduccionProporcional = 0.75f;
    [Tooltip("Multiplicador de tamaño por plano (0 = primer plano, 1 = segundo, 2 = tercero, 3 = cuarto).")]
    public List<float> multiplicadorPorPlano = new List<float> { 1f, 0.75f, 0.56f, 0.42f };

    [Header("Movimiento del pez")]
    public float velocidadMin = 1f;
    public float velocidadMax = 4f;
    [Tooltip("Velocidad de giro en el eje Y al tocar los límites del plano (grados/seg). 0 = giro instantáneo.")]
    public float velocidadGiroY = 360f;
    [Tooltip("Marcá true si el sprite dibujado mira hacia la derecha por defecto.")]
    public bool spriteMiraDerecha = true;
    public float amplitudBalanceoZ = 10f;
    public float velocidadBalanceoZ = 5f;
    public float amplitudVertical = 0.5f;
    public float velocidadVertical = 1f;

    [Header("Ajustes de render")]
    public float zOffset = -0.1f;
    public int sortingOrder = 0;

    private FileSystemWatcher watcher;
    private readonly Queue<string> pendingImagePaths = new Queue<string>();
    private readonly object queueLock = new object();
    private readonly List<Renderer> zonasSpawn = new List<Renderer>();
    private readonly List<int> bolsaIndicesPlano = new List<int>();

    void Start()
    {
        Debug.Log("pantallas detectadas " + Display.displays.Length);
        for (int i = 1; i < Display.displays.Length; i++)
            Display.displays[i].Activate();

        Application.runInBackground = true;

        if (!Application.isEditor)
        {
            watchFolder = Path.Combine(Path.GetDirectoryName(Application.dataPath), "WatchedImages");
            Debug.Log("Juego exportado");
        }

        if (!Directory.Exists(watchFolder))
            Directory.CreateDirectory(watchFolder);

        RebuildZonas();

        Camera cam = Camera.main;
        if (cam != null && cam.orthographic)
            Debug.LogWarning("Cámara ORTOGRÁFICA: la onda en Z no será visible.");

        watcher = new FileSystemWatcher(watchFolder);
        watcher.Filter = "*.*";
        watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite;
        watcher.Created += OnImageAdded;
        watcher.EnableRaisingEvents = true;
    }

    // Botón en el Inspector (click derecho sobre el componente) para diagnosticar
    [ContextMenu("Rebuild Spawn Zones")]
    void RebuildZonas()
    {
        zonasSpawn.Clear();
        bolsaIndicesPlano.Clear();
        HashSet<Renderer> unicos = new HashSet<Renderer>();

        for (int i = 0; i < planosSpawn.Count; i++)
        {
            Renderer r = planosSpawn[i];
            if (r == null)
            {
                Debug.LogWarning($"planosSpawn[{i}] es NULL. Revisá el Inspector.");
                continue;
            }
            if (!unicos.Add(r))
            {
                Debug.LogWarning($"planosSpawn[{i}] '{r.name}' está DUPLICADO. Se ignora.");
                continue;
            }
            zonasSpawn.Add(r);
        }

        // Fallback por tag si la lista quedó vacía
        if (zonasSpawn.Count == 0)
        {
            GameObject[] planos = GameObject.FindGameObjectsWithTag("PlanoSpawner");
            foreach (var go in planos)
            {
                Renderer rend = go.GetComponent<Renderer>();
                if (rend != null && unicos.Add(rend))
                    zonasSpawn.Add(rend);
            }
            if (zonasSpawn.Count > 0)
                Debug.Log($"Usando {zonasSpawn.Count} plano(s) por tag 'PlanoSpawner'.");
        }

        if (ordenarPlanosPorZ && zonasSpawn.Count > 1)
            zonasSpawn.Sort((a, b) => ObtenerBoundsMundo(a).center.z.CompareTo(ObtenerBoundsMundo(b).center.z));

        for (int i = 0; i < zonasSpawn.Count; i++)
        {
            Renderer r = zonasSpawn[i];
            Bounds bb = ObtenerBoundsMundo(r);
            float mult = ObtenerMultiplicadorPlano(i);
            Debug.Log($"Zona {i}: '{r.name}' center={bb.center} extents={bb.extents} " +
                      $"multTamaño={mult:F2} active={r.gameObject.activeInHierarchy}");
        }

        if (zonasSpawn.Count == 0)
            Debug.LogError("No hay planos de spawn válidos.");
        else
            Debug.Log($"✅ {zonasSpawn.Count} zona(s) activas: " +
                      string.Join(", ", zonasSpawn.ConvertAll(z => z.name)));
    }

    void OnImageAdded(object sender, FileSystemEventArgs e)
    {
        string ext = Path.GetExtension(e.FullPath).ToLower();
        if (ext == ".png" || ext == ".jpg" || ext == ".jpeg")
        {
            lock (queueLock)
                pendingImagePaths.Enqueue(e.FullPath);
        }
    }

    void Update()
    {
        string nextPath = null;
        lock (queueLock)
        {
            if (pendingImagePaths.Count > 0)
                nextPath = pendingImagePaths.Dequeue();
        }

        if (nextPath != null)
            LoadImage(nextPath);
    }

    void LoadImage(string path)
    {
        if (zonasSpawn.Count == 0)
        {
            Debug.LogError("FileWatcherAnchoNUEVO: sin zonas de spawn.");
            return;
        }

        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (IOException ex)
        {
            Debug.LogWarning($"No se pudo leer '{path}' todavía ({ex.Message}).");
            return;
        }

        Texture2D tex = new Texture2D(2, 2);
        tex.LoadImage(bytes);

        Sprite sprite = Sprite.Create(tex,
            new Rect(0, 0, tex.width, tex.height),
            new Vector2(0.5f, 0.5f));

        int idx = ElegirIndicePlano();
        Renderer zonaRend = zonasSpawn[idx];
        Bounds b = ObtenerBoundsMundo(zonaRend);

        bool desdeIzquierda = Random.value > 0.5f;
        float spawnX = desdeIzquierda ? b.min.x : b.max.x;
        float spawnY = Random.Range(b.min.y, b.max.y);
        float spawnZ = b.center.z + zOffset;

        float multiplicador = ObtenerMultiplicadorPlano(idx);
        float minPlano = Mathf.Min(tamañoMin, tamañoMax) * multiplicador;
        float maxPlano = Mathf.Max(tamañoMin, tamañoMax) * multiplicador;
        float tamaño = Random.Range(minPlano, maxPlano);

        Debug.Log($"Spawn '{Path.GetFileName(path)}' → idx={idx}/{zonasSpawn.Count - 1} " +
                  $"plano='{zonaRend.name}' tamaño={tamaño:F2} (mult={multiplicador:F2}) " +
                  $"centro={b.center} extents={b.extents} " +
                  $"pos=({spawnX:F2},{spawnY:F2},{spawnZ:F2}) desdeIzq={desdeIzquierda}");

        GameObject go = new GameObject(Path.GetFileName(path));
        go.transform.position = new Vector3(spawnX, spawnY, spawnZ);
        go.transform.localScale = new Vector3(tamaño, tamaño, 1f);

        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingOrder = sortingOrder;
        sr.flipX = false; // El giro lo maneja Movement rotando el eje Y

        ApplySingleShader(sr, tamaño);

        Movement move = go.AddComponent<Movement>();
        move.limitePantalla = b.extents.x;
        move.limiteVertical = b.extents.y;
        move.centro = new Vector2(b.center.x, b.center.y);
        move.direccionInicial = desdeIzquierda ? 1 : -1;
        move.speed = Random.Range(Mathf.Min(velocidadMin, velocidadMax), Mathf.Max(velocidadMin, velocidadMax));
        move.velocidadGiroY = velocidadGiroY;
        move.spriteMiraDerecha = spriteMiraDerecha;
        move.amplitudRotacion = amplitudBalanceoZ;
        move.velocidadRotacion = velocidadBalanceoZ;
        move.amplitudVertical = amplitudVertical;
        move.velocidadVertical = velocidadVertical;
    }

    int ElegirIndicePlano()
    {
        if (!distribucionEquitativa || zonasSpawn.Count <= 1)
            return Random.Range(0, zonasSpawn.Count);

        if (bolsaIndicesPlano.Count == 0)
        {
            for (int i = 0; i < zonasSpawn.Count; i++)
                bolsaIndicesPlano.Add(i);

            // Mezcla Fisher-Yates para repartir de forma pareja pero no predecible
            for (int i = bolsaIndicesPlano.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                int tmp = bolsaIndicesPlano[i];
                bolsaIndicesPlano[i] = bolsaIndicesPlano[j];
                bolsaIndicesPlano[j] = tmp;
            }
        }

        int elegido = bolsaIndicesPlano[bolsaIndicesPlano.Count - 1];
        bolsaIndicesPlano.RemoveAt(bolsaIndicesPlano.Count - 1);
        return elegido;
    }

    float ObtenerMultiplicadorPlano(int indice)
    {
        if (multiplicadorPorPlano != null && indice >= 0 && indice < multiplicadorPorPlano.Count)
            return Mathf.Max(0.01f, multiplicadorPorPlano[indice]);

        return Mathf.Max(0.01f, Mathf.Pow(reduccionProporcional, indice));
    }

    /// <summary>
    /// Calcula los bounds en mundo aunque el MeshRenderer del plano esté deshabilitado en el editor.
    /// </summary>
    Bounds ObtenerBoundsMundo(Renderer r)
    {
        if (r.enabled && r.bounds.size != Vector3.zero)
            return r.bounds;

        MeshFilter mf = r.GetComponent<MeshFilter>();
        if (mf != null && mf.sharedMesh != null)
            return TransformarBoundsLocales(r.transform, mf.sharedMesh.bounds);

        if (r is SpriteRenderer sr && sr.sprite != null)
            return TransformarBoundsLocales(r.transform, sr.sprite.bounds);

        Collider col = r.GetComponent<Collider>();
        if (col != null && col.enabled)
            return col.bounds;

        return new Bounds(r.transform.position, r.transform.lossyScale);
    }

    static Bounds TransformarBoundsLocales(Transform t, Bounds localBounds)
    {
        Vector3 min = localBounds.min;
        Vector3 max = localBounds.max;

        Bounds worldBounds = new Bounds(t.TransformPoint(localBounds.center), Vector3.zero);
        for (int ix = 0; ix < 2; ix++)
        {
            for (int iy = 0; iy < 2; iy++)
            {
                for (int iz = 0; iz < 2; iz++)
                {
                    Vector3 corner = new Vector3(
                        ix == 0 ? min.x : max.x,
                        iy == 0 ? min.y : max.y,
                        iz == 0 ? min.z : max.z);
                    worldBounds.Encapsulate(t.TransformPoint(corner));
                }
            }
        }
        return worldBounds;
    }

    void ApplySingleShader(SpriteRenderer sr, float tamaño)
    {
        if (shaderOndulacion == null)
        {
            Debug.LogWarning("FileWatcherAnchoNUEVO: shaderOndulacion sin asignar.");
            return;
        }

        Material mat = new Material(shaderOndulacion);

        float s = waveSpeed;
        float f = waveFreq;
        float a = waveAmp;

        if (waveRandomVariation > 0f)
        {
            s *= Mathf.Max(0.2f, 1f + Random.Range(-waveRandomVariation, waveRandomVariation));
            f *= Mathf.Max(0.2f, 1f + Random.Range(-waveRandomVariation, waveRandomVariation));
            a *= Mathf.Max(0.3f, 1f + Random.Range(-waveRandomVariation, waveRandomVariation));
        }

        // Compensar escala para que la amplitud en MUNDO sea constante
        float aCompensada = a / Mathf.Max(0.01f, tamaño);

        mat.SetFloat("_WaveSpeed", s);
        mat.SetFloat("_WaveFreq", f);
        mat.SetFloat("_WaveAmp", aCompensada);
        mat.SetFloat("_CutoffThreshold", cutoffThreshold);
        mat.SetFloat("_Feather", feather);

        sr.material = mat;
    }

    void OnDrawGizmosSelected()
    {
        for (int i = 0; i < planosSpawn.Count; i++)
        {
            Renderer r = planosSpawn[i];
            if (r == null) continue;
            Bounds b = ObtenerBoundsMundo(r);
            Gizmos.color = Color.Lerp(Color.cyan, Color.blue, planosSpawn.Count > 1 ? (float)i / (planosSpawn.Count - 1) : 0f);
            Gizmos.DrawWireCube(b.center, new Vector3(b.size.x, b.size.y, 0.05f));
        }
    }

    void OnDestroy()
    {
        watcher?.Dispose();
    }
}