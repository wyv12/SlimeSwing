using System.Collections.Generic;
using UnityEngine;

public class GameBootstrap : MonoBehaviour
{
    private enum GameState { MainMenu, Playing, Transitioning, Paused, GameOver, Victory }

    public enum SoundCue { Menu, Grapple, Hurt, TurretShot, TurretDestroyed }

    private const float LevelTransitionDuration = 1.6f;
    private const int LevelCount = 10;
    private const int MaxLives = 3;
    private const float MusicCrossfadeDuration = 1.15f;

    private struct PlatformSpec
    {
        public Vector2 center;
        public Vector2 size;

        public PlatformSpec(float x, float y, float width, float height)
        {
            center = new Vector2(x, y);
            size = new Vector2(width, height);
        }
    }

    private sealed class LevelSpec
    {
        public string title;
        public Vector2 size;
        public PlatformSpec[] platforms;
        public Vector2[] anchors;
        public Vector2[] turrets;

        public LevelSpec(string levelTitle, PlatformSpec[] ledges, Vector2[] grapplePoints, Vector2[] sentries)
        {
            title = levelTitle;
            size = new Vector2(24f, 14f);
            platforms = ledges;
            anchors = grapplePoints;
            turrets = sentries;
        }
    }

    private static GameBootstrap instance;
    private GameState state = GameState.MainMenu;
    private Camera gameCamera;
    private Vector3 cameraHome;
    private Transform levelRoot;
    private SlimeController player;
    private LevelSpec currentLevel;
    private AudioSource soundSource;
    private readonly Dictionary<SoundCue, AudioClip> soundClips = new Dictionary<SoundCue, AudioClip>();
    private readonly AudioSource[] musicSources = new AudioSource[2];
    private AudioClip noirJazzMusic;
    private AudioClip turretChaseMusic;
    private int activeMusicIndex;
    private int fadingMusicFrom = -1;
    private int fadingMusicTo = -1;
    private float musicFadeTimer;
    private float chaseSightTimer;
    private float chaseReleaseTimer;
    private bool chaseMusicActive;
    private bool musicPaused;
    private System.Random layoutRandom = new System.Random();
    private LevelSpec[] runLevels;
    private int runNumber;

    private int levelIndex;
    private int lives = MaxLives;
    private int score;
    private int turretsRemaining;
    private Vector2 spawnPosition = new Vector2(-10f, -4.45f);
    private float transitionTimer;
    private int completedLevel;
    private bool transitionLoadedNext;
    private bool transitioningToVictory;
    private bool soundEnabled = true;
    private float damageFlashTimer;
    private float damageMessageTimer;
    private float cameraShakeTimer;

    public bool IsPlaying { get { return state == GameState.Playing; } }
    public Transform PlayerTransform { get { return player != null ? player.transform : null; } }
    public int CurrentLevel { get { return levelIndex + 1; } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureGameExists()
    {
        if (FindAnyObjectByType<GameBootstrap>() == null)
            new GameObject("Slime Swing Runtime").AddComponent<GameBootstrap>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        Application.targetFrameRate = 60;
        Time.timeScale = 1f;
        Physics2D.gravity = new Vector2(0f, -18f);
        CreateCamera();
        CreateSoundEffects();
        CreateMusic();
        LoadLevel(0);
        FitCameraToArena();
        SetState(GameState.MainMenu);
    }

    private void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
            Time.timeScale = 1f;
        }
    }

    private void Update()
    {
        bool startFromKeyboard = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) ||
            Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.D) ||
            Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.RightArrow);
        if (state == GameState.MainMenu && startFromKeyboard)
        {
            StartGame();
        }

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (state == GameState.Playing)
                SetState(GameState.Paused);
            else if (state == GameState.Paused)
                SetState(GameState.Playing);
        }

        if (state == GameState.Playing)
        {
            if (player != null && player.transform.position.y < -8f)
                PlayerHit(spawnPosition + Vector2.down * 4f);
        }
        else if (state == GameState.Transitioning)
        {
            AdvanceLevelTransition();
        }

        damageFlashTimer = Mathf.Max(0f, damageFlashTimer - Time.unscaledDeltaTime);
        damageMessageTimer = Mathf.Max(0f, damageMessageTimer - Time.unscaledDeltaTime);
        cameraShakeTimer = Mathf.Max(0f, cameraShakeTimer - Time.unscaledDeltaTime);
        ApplyCameraShake();
        UpdateMusic();
    }

    private void CreateCamera()
    {
        gameCamera = Camera.main;
        if (gameCamera == null)
        {
            GameObject cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            gameCamera = cameraObject.AddComponent<Camera>();
        }

        if (FindObjectsByType<AudioListener>().Length == 0)
            gameCamera.gameObject.AddComponent<AudioListener>();

        gameCamera.orthographic = true;
        gameCamera.clearFlags = CameraClearFlags.SolidColor;
        gameCamera.backgroundColor = new Color(0.025f, 0.045f, 0.06f);
        gameCamera.orthographicSize = 7f;
        cameraHome = new Vector3(0f, 0f, -10f);
        gameCamera.transform.position = cameraHome;
    }

    private void CreateSoundEffects()
    {
        soundSource = gameObject.AddComponent<AudioSource>();
        soundSource.playOnAwake = false;
        soundSource.spatialBlend = 0f;
        soundSource.volume = 0.8f;

        soundClips[SoundCue.Menu] = MakeTone("Menu blip", 0.07f, 720f, 980f, 0f);
        soundClips[SoundCue.Grapple] = MakeTone("Tendril latch", 0.14f, 280f, 720f, 0f);
        soundClips[SoundCue.Hurt] = MakeTone("Slime hurt", 0.24f, 210f, 68f, 0.45f);
        soundClips[SoundCue.TurretShot] = MakeTone("Sentry pop", 0.08f, 590f, 190f, 0.12f);
        soundClips[SoundCue.TurretDestroyed] = MakeTone("Turret splat", 0.3f, 310f, 48f, 0.62f);
    }

    private AudioClip MakeTone(string clipName, float duration, float startFrequency, float endFrequency, float noiseMix)
    {
        const int sampleRate = 22050;
        int sampleCount = Mathf.CeilToInt(sampleRate * duration);
        float[] samples = new float[sampleCount];
        float phase = 0f;

        for (int i = 0; i < sampleCount; i++)
        {
            float t = i / (float)sampleCount;
            float frequency = Mathf.Lerp(startFrequency, endFrequency, t);
            phase += 2f * Mathf.PI * frequency / sampleRate;
            float tone = Mathf.Sin(phase);
            float noise = Random.Range(-1f, 1f);
            float envelope = Mathf.Clamp01(Mathf.Min(t * 16f, (1f - t) * 7f));
            samples[i] = Mathf.Lerp(tone, noise, noiseMix) * envelope * 0.35f;
        }

        AudioClip clip = AudioClip.Create(clipName, sampleCount, 1, sampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    public void PlaySoundEffect(SoundCue cue)
    {
        if (!soundEnabled || soundSource == null)
            return;

        AudioClip clip;
        if (soundClips.TryGetValue(cue, out clip) && clip != null)
        {
            float volume = cue == SoundCue.TurretShot ? 0.35f : 1f;
            soundSource.PlayOneShot(clip, volume);
        }
    }

    private void ToggleSound()
    {
        soundEnabled = !soundEnabled;
        if (soundEnabled)
            PlaySoundEffect(SoundCue.Menu);
    }

    private void CreateMusic()
    {
        noirJazzMusic = CreateJazzLoop(false);
        turretChaseMusic = CreateJazzLoop(true);

        for (int i = 0; i < musicSources.Length; i++)
        {
            musicSources[i] = gameObject.AddComponent<AudioSource>();
            musicSources[i].playOnAwake = false;
            musicSources[i].loop = true;
            musicSources[i].spatialBlend = 0f;
            musicSources[i].volume = 0f;
        }

        if (noirJazzMusic != null)
        {
            musicSources[0].clip = noirJazzMusic;
            musicSources[0].volume = 0.34f;
            musicSources[0].Play();
        }
    }

    private AudioClip CreateJazzLoop(bool chase)
    {
        const int sampleRate = 22050;
        const float tau = Mathf.PI * 2f;
        int bpm = chase ? 108 : 74;
        float beatSeconds = 60f / bpm;
        int frameCount = Mathf.RoundToInt(sampleRate * 8f * 4f * beatSeconds);
        float[] samples = new float[frameCount * 2];

        int[] roots = { 38, 43, 46, 45, 38, 41, 43, 45 };
        int[][] chords =
        {
            new[] { 62, 65, 69, 72, 76 }, new[] { 67, 70, 74, 77, 81 },
            new[] { 70, 74, 77, 81, 84 }, new[] { 69, 73, 76, 79, 82 },
            new[] { 62, 65, 69, 72, 76 }, new[] { 65, 69, 72, 76, 79 },
            new[] { 67, 70, 74, 77, 81 }, new[] { 69, 73, 76, 79, 82 }
        };
        int[] noirMelody =
        {
            74,-1,77,-1,79,77,74,-1,69,-1,72,74,-1,77,-1,-1,
            74,-1,77,79,-1,81,79,-1,77,-1,74,-1,72,-1,69,-1,
            70,-1,74,-1,77,74,-1,72,70,-1,72,74,-1,77,-1,-1,
            69,-1,73,-1,76,79,76,-1,73,-1,69,-1,68,-1,69,-1
        };
        int[] chaseMelody =
        {
            74,77,79,-1,81,79,77,74,72,74,77,-1,79,77,74,-1,
            74,77,79,81,84,81,79,-1,77,79,81,-1,79,77,74,-1,
            70,74,77,-1,79,77,74,70,72,74,77,79,77,74,72,-1,
            69,73,76,79,82,79,76,-1,73,76,79,82,79,76,73,-1
        };
        int[] melody = chase ? chaseMelody : noirMelody;
        float[] frequencies = new float[128];
        for (int note = 0; note < frequencies.Length; note++)
            frequencies[note] = 440f * Mathf.Pow(2f, (note - 69) / 12f);

        uint noiseState = chase ? 0x137acc11u : 0x3b98215du;
        float peak = 0f;
        for (int i = 0; i < frameCount; i++)
        {
            float time = i / (float)sampleRate;
            float beatPosition = time / beatSeconds;
            int beatNumber = Mathf.FloorToInt(beatPosition);
            int beatInBar = beatNumber % 4;
            int bar = beatNumber / 4 % roots.Length;
            float beatAge = time - beatNumber * beatSeconds;
            float attack = Mathf.Min(1f, beatAge / 0.012f);
            float left = 0f;
            float right = 0f;

            int bassNote = roots[bar] + (beatInBar == 0 || beatInBar == 2 ? 0 : beatInBar == 1 ? 7 : 12);
            float bassPhase = tau * frequencies[bassNote] * time;
            float bass = (Mathf.Sin(bassPhase) + 0.2f * Mathf.Sin(2f * bassPhase) + 0.055f * Mathf.Sin(3f * bassPhase)) *
                Mathf.Exp(-beatAge * (chase ? 4.8f : 3.4f)) * attack * (chase ? 0.19f : 0.17f);
            left += bass * 0.72f;
            right += bass * 0.72f;

            int chordBeat = beatNumber / 2 * 2;
            float chordAge = time - chordBeat * beatSeconds;
            if (chordAge < 1.18f)
            {
                int chordBar = chordBeat / 4 % chords.Length;
                float envelope = Mathf.Exp(-chordAge * (chase ? 2.7f : 2.15f)) * Mathf.Min(1f, chordAge / 0.008f);
                for (int noteIndex = 0; noteIndex < chords[chordBar].Length; noteIndex++)
                {
                    float phase = tau * frequencies[chords[chordBar][noteIndex]] * time + noteIndex * 0.013f;
                    float key = (Mathf.Sin(phase) + 0.16f * Mathf.Sin(2f * phase) + 0.06f * Mathf.Sin(3f * phase)) *
                        envelope * (chase ? 0.032f : 0.037f);
                    left += key * (noteIndex % 2 == 0 ? 0.68f : 0.47f);
                    right += key * (noteIndex % 2 == 0 ? 0.47f : 0.68f);
                }
            }

            int leadStep = Mathf.FloorToInt(beatPosition * 2f);
            int leadNote = melody[leadStep % melody.Length];
            float leadAge = time - leadStep * beatSeconds * 0.5f;
            if (leadNote >= 0 && leadAge < beatSeconds * 0.47f)
            {
                float vibrato = 1f + 0.0032f * Mathf.Sin(tau * 5.1f * leadAge);
                float phase = tau * frequencies[leadNote] * vibrato * time;
                float envelope = Mathf.Min(1f, leadAge / 0.025f) * Mathf.Exp(-leadAge * (chase ? 2.8f : 2.25f));
                float sax = (Mathf.Sin(phase) + 0.36f * Mathf.Sin(2f * phase) + 0.16f * Mathf.Sin(3f * phase) +
                    0.055f * Mathf.Sin(4f * phase)) * envelope * (chase ? 0.095f : 0.083f);
                left += sax * 0.47f;
                right += sax * 0.72f;
            }

            if (beatInBar == 0 || beatInBar == 2)
            {
                float sweep = 54f - 18f * Mathf.Min(1f, beatAge * 3f);
                float kick = Mathf.Sin(tau * sweep * beatAge) * Mathf.Exp(-beatAge * 18f) * attack * (chase ? 0.17f : 0.12f);
                left += kick * 0.7f;
                right += kick * 0.7f;
            }

            if (beatInBar == 1 || beatInBar == 3)
            {
                noiseState ^= noiseState << 13; noiseState ^= noiseState >> 17; noiseState ^= noiseState << 5;
                float brushNoise = noiseState / (float)uint.MaxValue * 2f - 1f;
                float brush = brushNoise * Mathf.Exp(-beatAge * (chase ? 17f : 21f)) * (chase ? 0.035f : 0.022f);
                left += brush * 0.55f;
                right += brush * 0.8f;
            }

            int rideDivisor = chase ? 4 : 2;
            int rideStep = Mathf.FloorToInt(beatPosition * rideDivisor);
            float rideAge = time - rideStep * beatSeconds / rideDivisor;
            if (rideAge < 0.085f && rideStep % 2 == 0)
            {
                noiseState ^= noiseState << 13; noiseState ^= noiseState >> 17; noiseState ^= noiseState << 5;
                float rideNoise = noiseState / (float)uint.MaxValue * 2f - 1f;
                float shimmer = (rideNoise * 0.72f + Mathf.Sin(tau * 6900f * rideAge) * 0.28f) *
                    Mathf.Exp(-rideAge * (chase ? 28f : 34f)) * (chase ? 0.02f : 0.012f);
                left += shimmer * 0.45f;
                right += shimmer * 0.85f;
            }

            noiseState ^= noiseState << 13; noiseState ^= noiseState >> 17; noiseState ^= noiseState << 5;
            float vinyl = (noiseState / (float)uint.MaxValue * 2f - 1f) * 0.0014f;
            float edgeFade = Mathf.Clamp01(Mathf.Min(i / (sampleRate * 0.045f), (frameCount - 1 - i) / (sampleRate * 0.045f)));
            int sampleIndex = i * 2;
            samples[sampleIndex] = (left + vinyl) * edgeFade;
            samples[sampleIndex + 1] = (right + vinyl) * edgeFade;
            peak = Mathf.Max(peak, Mathf.Max(Mathf.Abs(samples[sampleIndex]), Mathf.Abs(samples[sampleIndex + 1])));
        }

        float gain = peak > 0.001f ? Mathf.Min(1.5f, 0.78f / peak) : 1f;
        for (int i = 0; i < samples.Length; i++)
            samples[i] = Mathf.Clamp(samples[i] * gain, -0.97f, 0.97f);

        AudioClip clip = AudioClip.Create(chase ? "Turret Chase Jazz" : "Noir Jazz", frameCount, 2, sampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private void UpdateMusic()
    {
        if (musicSources[0] == null || noirJazzMusic == null)
            return;

        if (state == GameState.Paused)
        {
            if (!musicPaused)
            {
                for (int i = 0; i < musicSources.Length; i++)
                    musicSources[i].Pause();
                musicPaused = true;
            }
            return;
        }

        if (musicPaused)
        {
            for (int i = 0; i < musicSources.Length; i++)
                musicSources[i].UnPause();
            musicPaused = false;
        }

        bool seesPlayer = state == GameState.Playing && player != null && AnyTurretCanSeePlayer();
        if (seesPlayer)
        {
            chaseSightTimer += Time.unscaledDeltaTime;
            chaseReleaseTimer = 0f;
            if (chaseSightTimer >= 0.28f)
                chaseMusicActive = true;
        }
        else
        {
            chaseSightTimer = 0f;
            if (chaseMusicActive)
            {
                chaseReleaseTimer += Time.unscaledDeltaTime;
                if (chaseReleaseTimer >= 1.25f)
                {
                    chaseMusicActive = false;
                    chaseReleaseTimer = 0f;
                }
            }
        }

        AudioClip desired = chaseMusicActive ? turretChaseMusic : noirJazzMusic;
        if (desired != null && musicSources[activeMusicIndex].clip != desired &&
            (fadingMusicTo < 0 || musicSources[fadingMusicTo].clip != desired))
            BeginMusicCrossfade(desired);

        if (fadingMusicFrom >= 0 && fadingMusicTo >= 0)
        {
            musicFadeTimer += Time.unscaledDeltaTime;
            float blend = Mathf.Clamp01(musicFadeTimer / MusicCrossfadeDuration);
            musicSources[fadingMusicFrom].volume = 0.34f * (1f - blend);
            musicSources[fadingMusicTo].volume = 0.34f * blend;
            if (blend >= 1f)
            {
                musicSources[fadingMusicFrom].Stop();
                musicSources[fadingMusicFrom].clip = null;
                musicSources[fadingMusicFrom].volume = 0f;
                musicSources[fadingMusicTo].volume = 0.34f;
                fadingMusicFrom = -1;
                fadingMusicTo = -1;
            }
        }
    }

    private void BeginMusicCrossfade(AudioClip clip)
    {
        int nextIndex = 1 - activeMusicIndex;
        AudioSource incoming = musicSources[nextIndex];
        incoming.Stop();
        incoming.clip = clip;
        incoming.volume = 0f;
        incoming.Play();
        fadingMusicFrom = activeMusicIndex;
        fadingMusicTo = nextIndex;
        activeMusicIndex = nextIndex;
        musicFadeTimer = 0f;
    }

    private bool AnyTurretCanSeePlayer()
    {
        TurretEnemy[] sentries = FindObjectsByType<TurretEnemy>();
        for (int i = 0; i < sentries.Length; i++)
        {
            if (sentries[i] != null && sentries[i].IsAlive && sentries[i].CanSeePlayer())
                return true;
        }
        return false;
    }

    private void FitCameraToArena()
    {
        if (gameCamera == null || currentLevel == null)
            return;

        float halfHeight = currentLevel.size.y * 0.5f;
        float halfWidth = currentLevel.size.x * 0.5f;
        gameCamera.orthographicSize = Mathf.Max(halfHeight, halfWidth / Mathf.Max(0.5f, gameCamera.aspect));
        cameraHome = new Vector3(0f, 0f, -10f);
        gameCamera.transform.position = cameraHome;
    }

    private void ApplyCameraShake()
    {
        if (gameCamera == null)
            return;

        float strength = cameraShakeTimer <= 0f ? 0f : cameraShakeTimer * 0.72f;
        float phase = Time.unscaledTime * 62f;
        gameCamera.transform.position = cameraHome + new Vector3(Mathf.Sin(phase) * strength, Mathf.Cos(phase * 1.37f) * strength, 0f);
    }

    private LevelSpec MakeLevel(int index)
    {
        PlatformSpec[] platforms = GenerateRandomPlatforms(index);
        Vector2[] turrets = GenerateRandomTurrets(index, platforms);
        Vector2[] anchors = GenerateRandomAnchors(index, platforms, turrets);
        return new LevelSpec("SECTOR " + (index + 1), platforms, anchors, turrets);
    }

    private PlatformSpec[] GenerateRandomPlatforms(int index)
    {
        int platformCount = Mathf.Min(7, 4 + index / 3 + layoutRandom.Next(0, 2));
        float[] heightBands = { -3.15f, -1.5f, 0.15f, 1.8f, 3.45f };
        int firstBand = layoutRandom.Next(0, heightBands.Length);
        int bandStep = layoutRandom.Next(1, heightBands.Length);
        PlatformSpec[] platforms = new PlatformSpec[platformCount];

        for (int i = 0; i < platformCount; i++)
        {
            float width = RandomRange(2.8f, 4.1f);
            float lane = Mathf.Lerp(-8.1f, 8.1f, i / (float)(platformCount - 1));
            float x = Mathf.Clamp(lane + RandomRange(-0.55f, 0.55f), -10.2f + width * 0.5f, 10.2f - width * 0.5f);
            int band = (firstBand + i * bandStep) % heightBands.Length;
            float y = heightBands[band] + RandomRange(-0.05f, 0.05f);
            platforms[i] = new PlatformSpec(x, y, width, 0.5f);
        }

        return platforms;
    }

    private Vector2[] GenerateRandomTurrets(int index, PlatformSpec[] platforms)
    {
        int turretCount = Mathf.Min(platforms.Length, 3 + index / 2);
        List<int> platformOrder = new List<int>(platforms.Length);
        for (int i = 0; i < platforms.Length; i++)
            platformOrder.Add(i);

        for (int i = 0; i < turretCount; i++)
        {
            int swapIndex = layoutRandom.Next(i, platformOrder.Count);
            int value = platformOrder[i];
            platformOrder[i] = platformOrder[swapIndex];
            platformOrder[swapIndex] = value;
        }

        Vector2[] turrets = new Vector2[turretCount];
        for (int i = 0; i < turretCount; i++)
        {
            PlatformSpec platform = platforms[platformOrder[i]];
            float horizontalRoom = Mathf.Max(0.15f, platform.size.x * 0.5f - 0.7f);
            float x = platform.center.x + RandomRange(-horizontalRoom, horizontalRoom);
            float y = platform.center.y + platform.size.y * 0.5f + 0.46f;
            turrets[i] = new Vector2(x, y);
        }

        return turrets;
    }

    private Vector2[] GenerateRandomAnchors(int index, PlatformSpec[] platforms, Vector2[] turrets)
    {
        int anchorCount = 5 + index / 3;
        List<Vector2> anchors = new List<Vector2>(anchorCount);

        for (int i = 0; i < anchorCount; i++)
        {
            bool placed = false;
            for (int attempt = 0; attempt < 80 && !placed; attempt++)
            {
                Vector2 candidate = new Vector2(RandomRange(-10.2f, 10.2f), RandomRange(0.8f, 5.8f));
                if (!IsAnchorPositionClear(candidate, anchors, platforms, turrets))
                    continue;

                anchors.Add(candidate);
                placed = true;
            }

            if (!placed)
            {
                float x = Mathf.Lerp(-9.5f, 9.5f, (i + 0.5f) / anchorCount);
                anchors.Add(new Vector2(x, 5.8f));
            }
        }

        return anchors.ToArray();
    }

    private bool IsAnchorPositionClear(Vector2 candidate, List<Vector2> anchors, PlatformSpec[] platforms, Vector2[] turrets)
    {
        for (int i = 0; i < anchors.Count; i++)
        {
            if (Vector2.Distance(candidate, anchors[i]) < 1.6f)
                return false;
        }

        for (int i = 0; i < turrets.Length; i++)
        {
            if (Vector2.Distance(candidate, turrets[i]) < 1.2f)
                return false;
        }

        for (int i = 0; i < platforms.Length; i++)
        {
            PlatformSpec platform = platforms[i];
            bool closeX = Mathf.Abs(candidate.x - platform.center.x) < platform.size.x * 0.5f + 0.45f;
            bool closeY = Mathf.Abs(candidate.y - platform.center.y) < platform.size.y * 0.5f + 0.45f;
            if (closeX && closeY)
                return false;
        }

        return true;
    }

    private float RandomRange(float min, float max)
    {
        return min + (float)layoutRandom.NextDouble() * (max - min);
    }

    private void GenerateRunLevels()
    {
        runNumber++;
        int seed = unchecked(System.Environment.TickCount ^ System.Guid.NewGuid().GetHashCode() ^ (runNumber * 7919));
        layoutRandom = new System.Random(seed);
        runLevels = new LevelSpec[LevelCount];

        for (int i = 0; i < runLevels.Length; i++)
            runLevels[i] = MakeLevel(i);
    }

    private void LoadLevel(int index)
    {
        if (levelRoot != null)
        {
            levelRoot.gameObject.SetActive(false);
            Destroy(levelRoot.gameObject);
        }

        levelIndex = Mathf.Clamp(index, 0, LevelCount - 1);
        currentLevel = runLevels != null && levelIndex < runLevels.Length && runLevels[levelIndex] != null
            ? runLevels[levelIndex]
            : MakeLevel(levelIndex);
        levelRoot = new GameObject("Arena " + (levelIndex + 1) + " - " + currentLevel.title).transform;
        spawnPosition = new Vector2(-10.1f, -4.5f);
        turretsRemaining = currentLevel.turrets.Length;
        CreateLevelArt();
        FitCameraToArena();
    }

    private void CreateLevelArt()
    {
        GameArt.RectObject("Factory backdrop", levelRoot, Vector2.zero, currentLevel.size, new Color(0.08f, 0.13f, 0.15f), -100);

        for (int i = 0; i < 12; i++)
        {
            float x = -10.5f + i * 1.9f;
            GameArt.RectObject("Backdrop seam", levelRoot, new Vector2(x, 0f), new Vector2(0.035f, 12.8f), new Color(0.11f, 0.17f, 0.18f), -90);
        }

        CreatePlatform(new Vector2(0f, -5.65f), new Vector2(24f, 0.9f), "Ground");
        CreatePlatform(new Vector2(-11.8f, 0f), new Vector2(0.45f, 14f), "Left boundary");
        CreatePlatform(new Vector2(11.8f, 0f), new Vector2(0.45f, 14f), "Right boundary");

        for (int i = 0; i < currentLevel.platforms.Length; i++)
            CreatePlatform(currentLevel.platforms[i].center, currentLevel.platforms[i].size, "Platform " + (i + 1));

        for (int i = 0; i < currentLevel.anchors.Length; i++)
            CreateAnchor(currentLevel.anchors[i]);
        for (int i = 0; i < currentLevel.turrets.Length; i++)
            CreateTurret(currentLevel.turrets[i]);
    }

    private void CreatePlatform(Vector2 center, Vector2 size, string platformName)
    {
        GameArt.RectObject(platformName + " shadow", levelRoot, center + new Vector2(0.1f, -0.12f), size, new Color(0.025f, 0.05f, 0.055f), 0);
        GameObject platform = GameArt.RectObject(platformName, levelRoot, center, size, new Color(0.25f, 0.34f, 0.34f), 1);
        platform.AddComponent<BoxCollider2D>();

        if (size.x > size.y)
        {
            GameArt.RectObject(platformName + " top edge", levelRoot,
                new Vector2(center.x, center.y + size.y * 0.5f - 0.035f),
                new Vector2(size.x * 0.96f, 0.07f), new Color(0.62f, 0.79f, 0.58f), 2);
            GameArt.RectObject(platformName + " scrape", levelRoot,
                new Vector2(center.x - size.x * 0.19f, center.y + size.y * 0.5f - 0.19f),
                new Vector2(size.x * 0.2f, 0.04f), new Color(0.15f, 0.22f, 0.22f), 3);
        }
    }

    private void CreateAnchor(Vector2 position)
    {
        GameObject anchor = new GameObject("Grapple knot");
        anchor.transform.SetParent(levelRoot, false);
        anchor.transform.localPosition = position;
        GameArt.CircleObject("Knot shadow", anchor.transform, new Vector2(0.06f, -0.08f), new Vector2(0.85f, 0.85f), new Color(0.015f, 0.045f, 0.05f), 12);
        GameArt.CircleObject("Glow ring", anchor.transform, Vector2.zero, new Vector2(0.64f, 0.64f), new Color(0.3f, 0.88f, 0.54f), 13);
        GameArt.CircleObject("Knot center", anchor.transform, Vector2.zero, new Vector2(0.24f, 0.24f), new Color(0.77f, 1f, 0.66f), 14);
        anchor.AddComponent<GrappleAnchor>();
    }

    private void CreateTurret(Vector2 location)
    {
        GameObject turret = new GameObject("Sentry turret");
        turret.transform.SetParent(levelRoot, false);
        turret.transform.localPosition = location;

        CircleCollider2D collider = turret.AddComponent<CircleCollider2D>();
        collider.radius = 0.46f;
        collider.isTrigger = true;

        GameArt.CircleObject("Sentry shadow", turret.transform, new Vector2(0.07f, -0.12f), new Vector2(1.04f, 0.44f), new Color(0.02f, 0.04f, 0.04f, 0.7f), 4);
        GameArt.CircleObject("Sentry base", turret.transform, Vector2.zero, new Vector2(0.88f, 0.84f), new Color(0.31f, 0.39f, 0.39f), 5);
        GameArt.CircleObject("Sentry face", turret.transform, new Vector2(0f, 0.04f), new Vector2(0.46f, 0.46f), new Color(1f, 0.42f, 0.22f), 6);
        GameArt.CircleObject("Sentry eye", turret.transform, new Vector2(0.04f, 0.06f), new Vector2(0.18f, 0.18f), new Color(0.14f, 0.07f, 0.06f), 7);

        GameObject barrel = new GameObject("Sentry barrel pivot");
        barrel.transform.SetParent(turret.transform, false);
        GameArt.RectObject("Sentry barrel", barrel.transform, new Vector2(0.34f, 0f), new Vector2(0.72f, 0.14f), new Color(0.74f, 0.79f, 0.7f), 7);
        turret.AddComponent<TurretEnemy>().Configure(this, barrel.transform);
    }

    private void SpawnPlayer()
    {
        GameObject slime = new GameObject("Slime");
        slime.transform.position = new Vector3(spawnPosition.x, spawnPosition.y, 0f);

        Rigidbody2D body = slime.AddComponent<Rigidbody2D>();
        body.gravityScale = 1f;
        body.linearDamping = 0.15f;
        body.constraints = RigidbodyConstraints2D.FreezeRotation;
        body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        body.interpolation = RigidbodyInterpolation2D.Interpolate;

        CircleCollider2D collider = slime.AddComponent<CircleCollider2D>();
        collider.radius = 0.42f;
        PhysicsMaterial2D slimeMaterial = new PhysicsMaterial2D("Slime grip");
        slimeMaterial.friction = 0.78f;
        slimeMaterial.bounciness = 0f;
        collider.sharedMaterial = slimeMaterial;

        GameArt.CircleObject("Slime shadow", slime.transform, new Vector2(0.04f, -0.42f), new Vector2(0.94f, 0.28f), new Color(0.015f, 0.03f, 0.035f, 0.55f), 4);
        Color slimeGreen = new Color(0.4f, 0.9f, 0.43f);
        GameArt.CircleObject("Slime body", slime.transform, Vector2.zero, new Vector2(0.95f, 0.82f), slimeGreen, 6);
        GameArt.CircleObject("Slime shine", slime.transform, new Vector2(-0.17f, 0.15f), new Vector2(0.25f, 0.12f), new Color(0.82f, 1f, 0.67f), 7);
        GameArt.CircleObject("Left eye", slime.transform, new Vector2(-0.16f, 0.03f), new Vector2(0.13f, 0.16f), new Color(0.97f, 1f, 0.9f), 8);
        GameArt.CircleObject("Right eye", slime.transform, new Vector2(0.14f, 0.03f), new Vector2(0.13f, 0.16f), new Color(0.97f, 1f, 0.9f), 8);
        GameArt.CircleObject("Left pupil", slime.transform, new Vector2(-0.13f, 0.02f), new Vector2(0.055f, 0.08f), new Color(0.05f, 0.15f, 0.12f), 9);
        GameArt.CircleObject("Right pupil", slime.transform, new Vector2(0.17f, 0.02f), new Vector2(0.055f, 0.08f), new Color(0.05f, 0.15f, 0.12f), 9);

        player = slime.AddComponent<SlimeController>();
        player.Configure(this, body);
        player.SetPhysicsActive(state != GameState.Transitioning);
        player.SetControllable(state == GameState.Playing);
    }

    private void StartGame()
    {
        Time.timeScale = 1f;
        lives = MaxLives;
        score = 0;
        transitionTimer = 0f;
        transitionLoadedNext = false;
        transitioningToVictory = false;
        GenerateRunLevels();

        if (player != null)
            Destroy(player.gameObject);
        player = null;
        DestroyProjectiles();
        LoadLevel(0);

        state = GameState.Playing;
        SpawnPlayer();
        SetState(GameState.Playing);
        PlaySoundEffect(SoundCue.Menu);
    }

    private void ReturnToMainMenu()
    {
        Time.timeScale = 1f;
        if (player != null)
            Destroy(player.gameObject);
        player = null;
        DestroyProjectiles();
        LoadLevel(0);
        SetState(GameState.MainMenu);
    }

    private void DestroyProjectiles()
    {
        Projectile[] shots = FindObjectsByType<Projectile>();
        for (int i = 0; i < shots.Length; i++)
            Destroy(shots[i].gameObject);
    }

    public void FireTurretBolt(Vector2 origin, Vector2 direction)
    {
        if (!IsPlaying)
            return;

        direction.Normalize();
        GameObject bolt = new GameObject("Sentry bolt");
        bolt.transform.position = origin;
        GameArt.CircleObject("Orange bolt", bolt.transform, Vector2.zero, new Vector2(0.2f, 0.2f), new Color(1f, 0.51f, 0.22f), 12);

        CircleCollider2D collider = bolt.AddComponent<CircleCollider2D>();
        collider.isTrigger = true;
        collider.radius = 0.12f;

        Rigidbody2D body = bolt.AddComponent<Rigidbody2D>();
        body.gravityScale = 0f;
        body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        body.constraints = RigidbodyConstraints2D.FreezeRotation;

        Projectile projectile = bolt.AddComponent<Projectile>();
        projectile.Configure(this);
        body.linearVelocity = direction * 7.2f;
        PlaySoundEffect(SoundCue.TurretShot);
    }

    public void PlayerHit()
    {
        if (player == null)
            return;

        PlayerHit((Vector2)player.transform.position - Vector2.right);
    }

    public void PlayerHit(Vector2 sourcePosition)
    {
        if (!IsPlaying || player == null || player.IsInvulnerable)
            return;

        lives = Mathf.Max(0, lives - 1);
        damageFlashTimer = 0.4f;
        damageMessageTimer = 0.8f;
        cameraShakeTimer = 0.25f;
        PlaySoundEffect(SoundCue.Hurt);
        player.SetInvulnerable(1.4f);
        if (player.transform.position.y < -7.5f)
            player.ReturnAfterFall(spawnPosition);
        player.PlayDamageReaction(sourcePosition);

        if (lives <= 0)
        {
            SetState(GameState.GameOver);
            player.SetPhysicsActive(false);
        }
    }

    public void TurretDestroyed(Vector2 position)
    {
        if (!IsPlaying || turretsRemaining <= 0)
            return;

        score += 150;
        turretsRemaining = Mathf.Max(0, turretsRemaining - 1);
        cameraShakeTimer = Mathf.Max(cameraShakeTimer, 0.12f);
        PlaySoundEffect(SoundCue.TurretDestroyed);
        SpawnTurretBurst(position);

        if (turretsRemaining == 0)
            CompleteLevel();
    }

    private void SpawnTurretBurst(Vector2 position)
    {
        for (int i = 0; i < 7; i++)
        {
            GameObject bit = GameArt.CircleObject("Sentry scrap", null, position, new Vector2(0.12f, 0.12f), i % 2 == 0 ? new Color(1f, 0.48f, 0.22f) : new Color(0.83f, 0.88f, 0.65f), 15);
            Rigidbody2D body = bit.AddComponent<Rigidbody2D>();
            body.gravityScale = 0.15f;
            body.linearDamping = 2f;
            body.angularDamping = 2f;
            Vector2 direction = Random.insideUnitCircle.normalized;
            body.linearVelocity = direction * Random.Range(2f, 5f);
            Destroy(bit, 0.65f);
        }
    }

    private void CompleteLevel()
    {
        if (!IsPlaying)
            return;

        score += 500;
        completedLevel = levelIndex + 1;
        transitioningToVictory = levelIndex >= LevelCount - 1;
        transitionLoadedNext = false;
        transitionTimer = LevelTransitionDuration;
        if (!transitioningToVictory)
            lives = Mathf.Min(MaxLives, lives + 1);
        SetState(GameState.Transitioning);
    }

    private void AdvanceLevelTransition()
    {
        transitionTimer -= Time.unscaledDeltaTime;

        if (!transitionLoadedNext && !transitioningToVictory && transitionTimer <= LevelTransitionDuration * 0.5f)
        {
            transitionLoadedNext = true;
            if (player != null)
                Destroy(player.gameObject);
            player = null;
            DestroyProjectiles();
            LoadLevel(levelIndex + 1);
            SpawnPlayer();
        }

        if (transitionTimer <= 0f)
        {
            transitionTimer = 0f;
            SetState(transitioningToVictory ? GameState.Victory : GameState.Playing);
        }
    }

    private void SetState(GameState next)
    {
        state = next;
        bool freezeTime = next == GameState.MainMenu || next == GameState.Paused || next == GameState.GameOver || next == GameState.Victory;
        Time.timeScale = freezeTime ? 0f : 1f;

        if (player == null)
            return;

        if (next == GameState.Playing)
        {
            player.SetPhysicsActive(true);
            player.SetControllable(true);
        }
        else if (next == GameState.Transitioning || next == GameState.GameOver || next == GameState.MainMenu)
        {
            player.SetControllable(false);
            player.SetPhysicsActive(false);
        }
    }

    private void OnGUI()
    {
        float scale = Mathf.Clamp(Screen.width / 1500f, 0.72f, 1.15f);

        if (state == GameState.MainMenu)
            DrawMainMenu(scale);
        else if (state == GameState.Playing)
            DrawHud(scale);
        else if (state == GameState.Transitioning)
            DrawLevelTransition(scale);
        else if (state == GameState.Paused)
            DrawPause(scale);
        else if (state == GameState.GameOver)
            DrawEnd(scale, false);
        else if (state == GameState.Victory)
            DrawEnd(scale, true);

        DrawDamageFlash(scale);
    }

    private GUIStyle TextStyle(float size, Color color, TextAnchor anchor, FontStyle fontStyle)
    {
        GUIStyle style = new GUIStyle(GUI.skin.label);
        style.fontSize = Mathf.RoundToInt(size);
        style.fontStyle = fontStyle;
        style.alignment = anchor;
        style.normal.textColor = color;
        style.wordWrap = true;
        return style;
    }

    private GUIStyle MakeButton(float scale)
    {
        GUIStyle button = new GUIStyle(GUI.skin.button);
        button.fontSize = Mathf.RoundToInt(18f * scale);
        button.fontStyle = FontStyle.Bold;
        button.normal.textColor = Color.white;
        button.hover.textColor = Color.white;
        button.active.textColor = Color.white;
        button.focused.textColor = Color.white;
        button.wordWrap = true;
        return button;
    }

    private void DrawBackdrop(float alpha)
    {
        GUI.color = new Color(0.012f, 0.025f, 0.035f, alpha);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    private void DrawPanel(Rect rect)
    {
        GUI.color = new Color(0.025f, 0.07f, 0.08f, 0.97f);
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = new Color(0.35f, 0.8f, 0.58f, 0.95f);
        GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, 2f), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.x, rect.yMax - 2f, rect.width, 2f), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    private bool DrawButton(Rect rect, string label, float scale, Color tint)
    {
        GUI.backgroundColor = tint;
        bool pressed = GUI.Button(rect, label, MakeButton(scale));
        GUI.backgroundColor = Color.white;
        if (pressed)
            PlaySoundEffect(SoundCue.Menu);
        return pressed;
    }

    private void DrawMainMenu(float scale)
    {
        DrawBackdrop(0.78f);
        float width = Mathf.Min(Screen.width - 36f, 900f * scale);
        float height = Mathf.Min(Screen.height - 36f, 560f * scale);
        Rect panel = new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
        DrawPanel(panel);

        GUI.Label(new Rect(panel.x + 30f * scale, panel.y + 28f * scale, panel.width - 60f * scale, 70f * scale),
            "SLIME SWING", TextStyle(42f * scale, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold));
        GUI.Label(new Rect(panel.x + 45f * scale, panel.y + 94f * scale, panel.width - 90f * scale, 36f * scale),
            "A tiny slime. A room full of loud sentries.", TextStyle(17f * scale, Color.white, TextAnchor.MiddleCenter, FontStyle.Normal));

        float leftX = panel.x + 58f * scale;
        float buttonWidth = panel.width * 0.34f;
        if (DrawButton(new Rect(leftX, panel.y + 176f * scale, buttonWidth, 54f * scale), "START RUN", scale, new Color(0.69f, 1f, 0.49f)))
            StartGame();
        GUI.Label(new Rect(leftX, panel.y + 230f * scale, buttonWidth, 24f * scale),
            "CLICK START OR PRESS ENTER / A / D",
            TextStyle(10f * scale, Color.white, TextAnchor.MiddleCenter, FontStyle.Normal));

        if (DrawButton(new Rect(leftX, panel.y + 264f * scale, buttonWidth, 44f * scale), soundEnabled ? "SOUND EFFECTS: ON" : "SOUND EFFECTS: OFF", scale, new Color(0.55f, 0.76f, 0.66f)))
            ToggleSound();

        Rect controls = new Rect(panel.x + panel.width * 0.47f, panel.y + 152f * scale, panel.width * 0.47f, panel.height - 190f * scale);
        DrawPanel(controls);
        GUI.Label(new Rect(controls.x + 18f * scale, controls.y + 12f * scale, controls.width - 36f * scale, 32f * scale),
            "CONTROLS", TextStyle(18f * scale, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold));
        string controlText = @"A / D or arrows  —  move and pump your swing
Hold SPACE  —  swing to the nearest marked dot
Aim at a marked dot and hold LEFT MOUSE  —  swing
Release SPACE or LEFT MOUSE  —  let go
There is no jump. Build speed by swinging.
Hit a turret at speed while attached to destroy it.
ESC  —  pause / resume

Clear a room by destroying every turret.
";
        GUI.Label(new Rect(controls.x + 18f * scale, controls.y + 50f * scale, controls.width - 36f * scale, controls.height - 58f * scale),
            controlText, TextStyle(14f * scale, Color.white, TextAnchor.UpperLeft, FontStyle.Normal));
    }

    private void DrawHud(float scale)
    {
        Rect panel = new Rect(18f, 18f, 325f * scale, 124f * scale);
        GUI.color = new Color(0.02f, 0.055f, 0.065f, 0.9f);
        GUI.DrawTexture(panel, Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUI.Label(new Rect(panel.x + 14f, panel.y + 5f, panel.width - 28f, 24f * scale),
            "LEVEL " + CurrentLevel + " / " + LevelCount + "   " + currentLevel.title,
            TextStyle(14f * scale, new Color(0.75f, 1f, 0.58f), TextAnchor.MiddleLeft, FontStyle.Bold));
        GUI.Label(new Rect(panel.x + 14f, panel.y + 31f * scale, panel.width - 28f, 22f * scale),
            "TURRETS LEFT  " + turretsRemaining,
            TextStyle(14f * scale, new Color(1f, 0.68f, 0.39f), TextAnchor.MiddleLeft, FontStyle.Bold));
        GUI.Label(new Rect(panel.x + 14f, panel.y + 56f * scale, 62f * scale, 22f * scale),
            "HEALTH", TextStyle(12f * scale, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold));
        for (int i = 0; i < MaxLives; i++)
        {
            GUI.color = i < lives ? new Color(1f, 0.4f, 0.3f) : new Color(0.24f, 0.31f, 0.31f);
            GUI.DrawTexture(new Rect(panel.x + (82f + i * 19f) * scale, panel.y + 60f * scale, 12f * scale, 12f * scale), Texture2D.whiteTexture);
        }
        GUI.color = Color.white;
        GUI.Label(new Rect(panel.x + 157f * scale, panel.y + 56f * scale, panel.width - 171f * scale, 22f * scale),
            "SCORE  " + score.ToString("0000"), TextStyle(13f * scale, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold));
        GUI.Label(new Rect(panel.x + 14f, panel.y + 86f * scale, panel.width - 28f, 28f * scale),
            "A/D move  •  SPACE swing  •  LMB aim  •  ESC pause",
            TextStyle(10f * scale, new Color(0.69f, 0.83f, 0.78f), TextAnchor.MiddleLeft, FontStyle.Normal));

        GUI.Label(new Rect(Screen.width - 330f * scale, 20f, 310f * scale, 26f * scale),
            "CLEAR THE ROOM: DESTROY EVERY TURRET",
            TextStyle(12f * scale, new Color(0.77f, 0.93f, 0.85f), TextAnchor.MiddleRight, FontStyle.Bold));

        if (chaseMusicActive)
            GUI.Label(new Rect(Screen.width - 330f * scale, 46f, 310f * scale, 24f * scale),
                "SENTRY HAS A CLEAR SHOT",
                TextStyle(12f * scale, new Color(1f, 0.52f, 0.34f), TextAnchor.MiddleRight, FontStyle.Bold));

        if (damageMessageTimer > 0f)
        {
            GUI.Label(new Rect(0f, Screen.height * 0.2f, Screen.width, 50f * scale),
                "HIT!  -1 HEART", TextStyle(27f * scale, new Color(1f, 0.5f, 0.35f), TextAnchor.MiddleCenter, FontStyle.Bold));
        }
    }

    private void DrawLevelTransition(float scale)
    {
        float progress = 1f - transitionTimer / LevelTransitionDuration;
        float fade = Mathf.Min(Mathf.Clamp01(progress / 0.24f), Mathf.Clamp01((1f - progress) / 0.28f));
        GUI.color = new Color(0.008f, 0.02f, 0.024f, 0.96f * fade);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);

        string heading = transitioningToVictory ? "ALL TEN ROOMS CLEARED" :
            transitionLoadedNext ? "ROOM " + CurrentLevel : "ROOM " + completedLevel + " CLEARED";
        string subheading = transitioningToVictory ? "THE GOO KEEPS ON ROLLING" :
            transitionLoadedNext ? currentLevel.title : "THE NEXT PLATFORM PIT IS READY";

        GUI.color = new Color(1f, 1f, 1f, fade);
        GUI.Label(new Rect(0f, Screen.height * 0.42f, Screen.width, 62f * scale), heading,
            TextStyle(34f * scale, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold));
        GUI.color = new Color(1f, 1f, 1f, fade);
        GUI.Label(new Rect(0f, Screen.height * 0.5f, Screen.width, 34f * scale), subheading,
            TextStyle(16f * scale, Color.white, TextAnchor.MiddleCenter, FontStyle.Normal));
        GUI.color = Color.white;
    }

    private void DrawPause(float scale)
    {
        DrawBackdrop(0.78f);
        float width = 430f * scale;
        float height = 420f * scale;
        Rect panel = new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
        DrawPanel(panel);
        GUI.Label(new Rect(panel.x + 20f, panel.y + 26f * scale, panel.width - 40f, 54f * scale),
            "PAUSED", TextStyle(38f * scale, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold));
        GUI.Label(new Rect(panel.x + 26f, panel.y + 84f * scale, panel.width - 52f, 52f * scale),
            @"A/D move   •   hold SPACE or LMB to swing
Ram a turret at speed while attached to destroy it",
            TextStyle(14f * scale, Color.white, TextAnchor.MiddleCenter, FontStyle.Normal));

        if (DrawButton(new Rect(panel.x + 74f * scale, panel.y + 155f * scale, panel.width - 148f * scale, 46f * scale), "RESUME", scale, new Color(0.69f, 1f, 0.49f)))
            SetState(GameState.Playing);
        if (DrawButton(new Rect(panel.x + 74f * scale, panel.y + 211f * scale, panel.width - 148f * scale, 42f * scale), "RESTART RUN", scale, new Color(0.55f, 0.76f, 0.66f)))
            StartGame();
        if (DrawButton(new Rect(panel.x + 74f * scale, panel.y + 263f * scale, panel.width - 148f * scale, 42f * scale), soundEnabled ? "SOUND EFFECTS: ON" : "SOUND EFFECTS: OFF", scale, new Color(0.45f, 0.64f, 0.58f)))
            ToggleSound();
        if (DrawButton(new Rect(panel.x + 74f * scale, panel.y + 315f * scale, panel.width - 148f * scale, 42f * scale), "MAIN MENU", scale, new Color(0.42f, 0.56f, 0.53f)))
            ReturnToMainMenu();
    }

    private void DrawEnd(float scale, bool won)
    {
        DrawBackdrop(0.82f);
        float width = 500f * scale;
        float height = 360f * scale;
        Rect panel = new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
        DrawPanel(panel);

        string heading = won ? "TEN ROOMS CLEARED!" : "SPLAT!";
        GUI.Label(new Rect(panel.x + 20f, panel.y + 30f * scale, panel.width - 40f, 58f * scale),
            heading, TextStyle(31f * scale, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold));
        GUI.Label(new Rect(panel.x + 25f, panel.y + 100f * scale, panel.width - 50f, 34f * scale),
            "FINAL SCORE  " + score.ToString("0000"), TextStyle(20f * scale, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold));
        GUI.Label(new Rect(panel.x + 25f, panel.y + 140f * scale, panel.width - 50f, 34f * scale),
            won ? "That was one impressive bit of slime." : "The sentries got you this round.",
            TextStyle(15f * scale, Color.white, TextAnchor.MiddleCenter, FontStyle.Normal));

        if (DrawButton(new Rect(panel.x + 90f * scale, panel.y + 205f * scale, panel.width - 180f * scale, 46f * scale), "PLAY AGAIN", scale, new Color(0.69f, 1f, 0.49f)))
            StartGame();
        if (DrawButton(new Rect(panel.x + 90f * scale, panel.y + 263f * scale, panel.width - 180f * scale, 42f * scale), "MAIN MENU", scale, new Color(0.48f, 0.66f, 0.59f)))
            ReturnToMainMenu();
    }

    private void DrawDamageFlash(float scale)
    {
        if (damageFlashTimer <= 0f)
            return;

        float alpha = Mathf.Clamp01(damageFlashTimer / 0.4f) * 0.22f;
        GUI.color = new Color(1f, 0.12f, 0.08f, alpha);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }
}
