using UnityEngine;
using UnityEngine.SceneManagement;

// Центральный менеджер звука для RTS-GAME:
// - 5 независимых каналов громкости (Общая, Музыка, Бой/SFX, Атмосфера/Ветер, Интерфейс) с сохранением в PlayerPrefs.
// - Фоновая музыка в меню (music_menu) и в бою (music_battle) с плавным перетеканием + шум ветра пустыни (ambient_desert).
// - Полноценный 3D-звук выстрелов, взрывов и телепортации с затуханием от расстояния до камеры и учётом тумана войны.
public class RTSAudioManager : MonoBehaviour
{
    private const string KeyMaster = "RTS_Audio_Master";
    private const string KeyMusic = "RTS_Audio_Music";
    private const string KeySfx = "RTS_Audio_Sfx";
    private const string KeyAmbient = "RTS_Audio_Ambient";
    private const string KeyUi = "RTS_Audio_Ui";

    public static RTSAudioManager Instance { get; private set; }

    public static float MasterVolume { get; private set; } = 0.85f;
    public static float MusicVolume { get; private set; } = 0.50f;
    public static float SfxVolume { get; private set; } = 0.85f;
    public static float AmbientVolume { get; private set; } = 0.45f;
    public static float UiVolume { get; private set; } = 0.75f;

    // 3D дистанция затухания звуков боя относительно камеры
    private const float SfxMinDist = 18f;
    private const float SfxMaxDist = 88f;
    private const int PoolSize = 24;

    private AudioSource musicSource;
    private AudioSource ambientSource;
    private AudioSource uiSource;
    private AudioSource[] sfxPool;
    private int poolIndex;

    private AudioClip clipMenuMusic;
    private AudioClip clipBattleMusic;
    private AudioClip clipDesertWind;

    private AudioClip[] clipsGauss;
    private AudioClip clipLordShot;
    private AudioClip clipUnitDie;
    private AudioClip clipBuildingExplode;
    private AudioClip clipSpawnTeleport;
    private AudioClip clipBuildComplete;

    private AudioClip clipUiClick;
    private AudioClip clipSelect;
    private AudioClip clipOrderMove;
    private AudioClip clipOrderFocus;

    private AudioClip targetMusic;
    private float targetAmbientWeight;
    private float musicFade = 1f;
    private float ambientFade = 0f;

    // Анти-спам: чтобы залп из 15 бойцов в один кадр не перегружал звук
    private float lastGaussTime = -10f;
    private float lastLordTime = -10f;
    private float lastDieTime = -10f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        EnsureInstance();
    }

    public static RTSAudioManager EnsureInstance()
    {
        if (Instance != null) return Instance;

        GameObject go = new GameObject("RTSAudioManager");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<RTSAudioManager>();
        return Instance;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        LoadSavedVolumes();
        LoadClips();
        SetupSources();

        SceneManager.sceneLoaded += OnSceneLoaded;
        ApplySceneAudio(SceneManager.GetActiveScene().name);
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Instance = null;
        }
    }

    private void LoadSavedVolumes()
    {
        MasterVolume = PlayerPrefs.GetFloat(KeyMaster, 0.85f);
        MusicVolume = PlayerPrefs.GetFloat(KeyMusic, 0.50f);
        SfxVolume = PlayerPrefs.GetFloat(KeySfx, 0.85f);
        AmbientVolume = PlayerPrefs.GetFloat(KeyAmbient, 0.45f);
        UiVolume = PlayerPrefs.GetFloat(KeyUi, 0.75f);
    }

    private void LoadClips()
    {
        clipMenuMusic = Resources.Load<AudioClip>("Audio/music_menu");
        clipBattleMusic = Resources.Load<AudioClip>("Audio/music_battle");
        clipDesertWind = Resources.Load<AudioClip>("Audio/ambient_desert");

        clipsGauss = new[]
        {
            Resources.Load<AudioClip>("Audio/sfx_gauss_1"),
            Resources.Load<AudioClip>("Audio/sfx_gauss_2"),
            Resources.Load<AudioClip>("Audio/sfx_gauss_3"),
        };
        clipLordShot = Resources.Load<AudioClip>("Audio/sfx_lord_shot");
        clipUnitDie = Resources.Load<AudioClip>("Audio/sfx_unit_die");
        clipBuildingExplode = Resources.Load<AudioClip>("Audio/sfx_building_explode");
        clipSpawnTeleport = Resources.Load<AudioClip>("Audio/sfx_spawn_teleport");
        clipBuildComplete = Resources.Load<AudioClip>("Audio/sfx_build_complete");

        clipUiClick = Resources.Load<AudioClip>("Audio/sfx_ui_click");
        clipSelect = Resources.Load<AudioClip>("Audio/sfx_select");
        clipOrderMove = Resources.Load<AudioClip>("Audio/sfx_order_move");
        clipOrderFocus = Resources.Load<AudioClip>("Audio/sfx_order_focus");
    }

    private void SetupSources()
    {
        musicSource = gameObject.AddComponent<AudioSource>();
        musicSource.loop = true;
        musicSource.playOnAwake = false;
        musicSource.spatialBlend = 0f;
        musicSource.priority = 0;

        ambientSource = gameObject.AddComponent<AudioSource>();
        ambientSource.loop = true;
        ambientSource.playOnAwake = false;
        ambientSource.spatialBlend = 0f;
        ambientSource.priority = 16;

        uiSource = gameObject.AddComponent<AudioSource>();
        uiSource.loop = false;
        uiSource.playOnAwake = false;
        uiSource.spatialBlend = 0f;
        uiSource.priority = 32;

        // Пул 3D-источников для выстрелов и взрывов (со стерео-панорамой и затуханием от дистанции камеры)
        sfxPool = new AudioSource[PoolSize];
        for (int i = 0; i < PoolSize; i++)
        {
            GameObject child = new GameObject($"SFX_3D_{i}");
            child.transform.SetParent(transform, false);
            AudioSource src = child.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 0.85f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = SfxMinDist;
            src.maxDistance = SfxMaxDist;
            src.dopplerLevel = 0f;
            src.spread = 35f;
            sfxPool[i] = src;
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ApplySceneAudio(scene.name);
    }

    private void ApplySceneAudio(string sceneName)
    {
        bool isMenu = sceneName.ToLowerInvariant().Contains("menu");
        targetMusic = isMenu ? clipMenuMusic : clipBattleMusic;
        targetAmbientWeight = isMenu ? 0f : 1f;

        if (ambientSource != null && clipDesertWind != null && !ambientSource.isPlaying && !isMenu)
        {
            ambientSource.clip = clipDesertWind;
            ambientSource.Play();
        }
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;

        // Плавная смена музыкальной темы между MainMenu и BattleScene
        if (musicSource != null)
        {
            if (musicSource.clip != targetMusic)
            {
                musicFade = Mathf.MoveTowards(musicFade, 0f, dt * 1.4f);
                if (musicFade <= 0.01f && targetMusic != null)
                {
                    musicSource.clip = targetMusic;
                    musicSource.Play();
                }
            }
            else
            {
                if (!musicSource.isPlaying && targetMusic != null)
                {
                    musicSource.Play();
                }

                musicFade = Mathf.MoveTowards(musicFade, 1f, dt * 0.9f);
            }

            musicSource.volume = MasterVolume * MusicVolume * musicFade * 0.65f;
        }

        // Плавное появление / затухание ветра пустыни в бою
        if (ambientSource != null)
        {
            ambientFade = Mathf.MoveTowards(ambientFade, targetAmbientWeight, dt * 0.8f);
            ambientSource.volume = MasterVolume * AmbientVolume * ambientFade * 0.55f;
            if (ambientFade <= 0.005f && ambientSource.isPlaying)
            {
                ambientSource.Stop();
            }
        }
    }

    // ---------- управление громкостью (вызывается из Настроек в меню и в бою) ----------

    public static void SetMasterVolume(float v)
    {
        MasterVolume = Mathf.Clamp01(v);
        PlayerPrefs.SetFloat(KeyMaster, MasterVolume);
        PlayerPrefs.Save();
    }

    public static void SetMusicVolume(float v)
    {
        MusicVolume = Mathf.Clamp01(v);
        PlayerPrefs.SetFloat(KeyMusic, MusicVolume);
        PlayerPrefs.Save();
    }

    public static void SetSfxVolume(float v)
    {
        SfxVolume = Mathf.Clamp01(v);
        PlayerPrefs.SetFloat(KeySfx, SfxVolume);
        PlayerPrefs.Save();
    }

    public static void SetAmbientVolume(float v)
    {
        AmbientVolume = Mathf.Clamp01(v);
        PlayerPrefs.SetFloat(KeyAmbient, AmbientVolume);
        PlayerPrefs.Save();
    }

    public static void SetUiVolume(float v)
    {
        UiVolume = Mathf.Clamp01(v);
        PlayerPrefs.SetFloat(KeyUi, UiVolume);
        PlayerPrefs.Save();
    }

    // ---------- 3D звуки боя (приглушаются, когда камера далеко, и скрываются в тумане войны) ----------

    private void Play3D(AudioClip clip, Vector3 worldPos, float volumeScale, float pitchMin, float pitchMax, bool ignoreFog = false)
    {
        if (clip == null || sfxPool == null) return;
        float baseVol = MasterVolume * SfxVolume * volumeScale;
        if (baseVol <= 0.005f) return;

        // Вражеские звуки глубоко в тумане войны не гремят
        if (!ignoreFog && FogOfWarManager.Instance != null && !FogOfWarManager.Instance.IsPositionVisible(worldPos))
        {
            return;
        }

        // Вычисляем расстояние до камеры: далеко — звук заметно приглушается или не проигрывается
        float distanceFactor = 1f;
        Camera cam = Camera.main;
        if (cam != null)
        {
            float dist = Vector3.Distance(cam.transform.position, worldPos);
            if (dist >= SfxMaxDist) return;

            if (dist > SfxMinDist)
            {
                float t = (dist - SfxMinDist) / (SfxMaxDist - SfxMinDist);
                distanceFactor = Mathf.Pow(1f - t, 1.5f);
            }
        }

        AudioSource src = sfxPool[poolIndex];
        poolIndex = (poolIndex + 1) % PoolSize;

        src.transform.position = worldPos;
        src.clip = clip;
        src.pitch = Random.Range(pitchMin, pitchMax);
        src.volume = baseVol * distanceFactor;
        src.Play();
    }

    private void PlayUI(AudioClip clip, float volumeScale, float pitch = 1f)
    {
        if (clip == null || uiSource == null) return;
        float vol = MasterVolume * UiVolume * volumeScale;
        if (vol <= 0.005f) return;

        uiSource.pitch = pitch;
        uiSource.PlayOneShot(clip, vol);
    }

    // ---------- публичные вызовы из геймплейных скриптов ----------

    public static void PlayGaussShot(Vector3 worldPos, bool heavy = false)
    {
        RTSAudioManager a = EnsureInstance();
        float now = Time.time;

        if (heavy)
        {
            if (now - a.lastLordTime < 0.08f) return;
            a.lastLordTime = now;
            a.Play3D(a.clipLordShot, worldPos, 0.78f, 0.94f, 1.05f);
            return;
        }

        if (now - a.lastGaussTime < 0.045f) return;
        a.lastGaussTime = now;

        if (a.clipsGauss != null && a.clipsGauss.Length > 0)
        {
            AudioClip c = a.clipsGauss[Random.Range(0, a.clipsGauss.Length)];
            a.Play3D(c, worldPos, 0.56f, 0.92f, 1.08f);
        }
    }

    public static void PlayUnitDie(Vector3 worldPos)
    {
        RTSAudioManager a = EnsureInstance();
        if (Time.time - a.lastDieTime < 0.09f) return;
        a.lastDieTime = Time.time;
        a.Play3D(a.clipUnitDie, worldPos, 0.65f, 0.90f, 1.08f);
    }

    public static void PlayBuildingExplode(Vector3 worldPos)
    {
        RTSAudioManager a = EnsureInstance();
        a.Play3D(a.clipBuildingExplode, worldPos, 0.95f, 0.92f, 1.04f, ignoreFog: true);
    }

    public static void PlaySpawnTeleport(Vector3 worldPos)
    {
        RTSAudioManager a = EnsureInstance();
        a.Play3D(a.clipSpawnTeleport, worldPos, 0.60f, 0.95f, 1.05f);
    }

    public static void PlayBuildComplete(Vector3 worldPos)
    {
        RTSAudioManager a = EnsureInstance();
        a.Play3D(a.clipBuildComplete, worldPos, 0.75f, 0.98f, 1.02f, ignoreFog: true);
    }

    public static void PlayUiClick()
    {
        EnsureInstance().PlayUI(Instance.clipUiClick, 0.55f, Random.Range(0.97f, 1.03f));
    }

    public static void PlaySelect()
    {
        EnsureInstance().PlayUI(Instance.clipSelect, 0.45f, Random.Range(0.96f, 1.04f));
    }

    public static void PlayOrderMove()
    {
        EnsureInstance().PlayUI(Instance.clipOrderMove, 0.42f, Random.Range(0.96f, 1.04f));
    }

    public static void PlayOrderFocus()
    {
        EnsureInstance().PlayUI(Instance.clipOrderFocus, 0.58f, 1f);
    }
}
