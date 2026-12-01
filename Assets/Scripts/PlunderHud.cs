using UnityEngine;

[RequireComponent(typeof(PlayerStats))]
public class PlunderHud : MonoBehaviour
{
    private enum MenuPage
    {
        Main,
        Settings,
        Controls
    }

    private const float DamageFeedbackDuration = 0.35f;
    private const float HpFlashDuration = 0.22f;

    private PlayerStats _stats;
    private PlayerCombat _combat;
    private DifficultyDirector _director;
    private ThirdPersonCamera _camera;
    private MenuPage menuPage;
    private float damageVignetteRemaining;
    private float damageVignetteStrength;
    private float hpFlashRemaining;
    private Texture2D damageVignetteTexture;

    private void Awake()
    {
        _stats = GetComponent<PlayerStats>();
        _combat = GetComponent<PlayerCombat>();
        _stats.OnDamageTaken += HandlePlayerDamage;
        _director = FindAnyObjectByType<DifficultyDirector>();
        Camera mainCamera = Camera.main;
        if (mainCamera != null)
            _camera = mainCamera.GetComponent<ThirdPersonCamera>();
        if (_camera == null)
            _camera = FindAnyObjectByType<ThirdPersonCamera>();

        CreateDamageVignetteTexture();
        if (!_stats.IsRunActive && _camera != null)
            _camera.SetCursorLocked(false);
    }

    private void Update()
    {
        damageVignetteRemaining = Mathf.Max(0f, damageVignetteRemaining - Time.unscaledDeltaTime);
        hpFlashRemaining = Mathf.Max(0f, hpFlashRemaining - Time.unscaledDeltaTime);
    }

    private void OnGUI()
    {
        if (_stats == null) return;
        if (!_stats.IsRunActive)
        {
            DrawRunMenu();
            return;
        }

        DrawDamageVignette();
        DrawTelemetry();
        DrawCrosshair();
        DrawEscalationBanner();
    }

    private void DrawRunMenu()
    {
        float width = 430f;
        float height = menuPage == MenuPage.Controls ? 435f : 340f;
        Rect panel = new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
        GUI.Box(panel, "KHORT'KHAAN");
        GUI.Label(new Rect(panel.x + 24f, panel.y + 42f, width - 48f, 30f),
            "Runic-witchcraft // bio-cybernetic arena");

        if (menuPage == MenuPage.Main)
        {
            if (GUI.Button(new Rect(panel.x + 75f, panel.y + 105f, 280f, 42f), "START RUN"))
            {
                _stats.StartRun();
                if (_camera != null)
                    _camera.SetCursorLocked(true);
            }

            if (GUI.Button(new Rect(panel.x + 75f, panel.y + 160f, 280f, 38f), "Settings"))
                menuPage = MenuPage.Settings;
            if (GUI.Button(new Rect(panel.x + 75f, panel.y + 210f, 280f, 38f), "Controls / Keybinds"))
                menuPage = MenuPage.Controls;
            GUI.Label(new Rect(panel.x + 45f, panel.y + 270f, width - 90f, 24f),
                "Choose a page, then start the run.");
            return;
        }

        if (menuPage == MenuPage.Settings)
        {
            GUI.Label(new Rect(panel.x + 40f, panel.y + 100f, 250f, 24f), "Mouse sensitivity");
            if (_camera != null)
            {
                float sensitivity = GUI.HorizontalSlider(
                    new Rect(panel.x + 40f, panel.y + 134f, 270f, 24f),
                    _camera.MouseSensitivity,
                    0.2f,
                    5f);
                _camera.MouseSensitivity = sensitivity;
                GUI.Label(new Rect(panel.x + 320f, panel.y + 132f, 70f, 24f),
                    $"{_camera.MouseSensitivity:0.0}x");
            }
            else
            {
                GUI.Label(new Rect(panel.x + 40f, panel.y + 134f, width - 80f, 24f),
                    "Camera sensitivity is unavailable.");
            }

            GUI.Label(new Rect(panel.x + 40f, panel.y + 185f, width - 80f, 44f),
                "Settings are applied immediately.");
        }
        else
        {
            string[] controls =
            {
                "Move: W A S D / Arrow keys",
                "Jump: Space",
                "Dash: Left Shift",
                "Primary combo: Left Mouse / J",
                "Dash-Strike: Right Mouse / E",
                "Runic-Bio Shockwave: Q / R",
                "Grab: F / Middle Mouse",
                "Throw held target: F / Middle Mouse / G",
                "Fire kinetic slug: G",
                "Weapon test: 1-7 equip / Tab cycle",
                "Cursor lock: Escape"
            };
            for (int i = 0; i < controls.Length; i++)
                GUI.Label(new Rect(panel.x + 42f, panel.y + 82f + i * 25f, width - 84f, 24f), controls[i]);
        }

        if (GUI.Button(new Rect(panel.x + 75f, panel.y + height - 58f, 280f, 36f), "Back"))
            menuPage = MenuPage.Main;
    }

    private void DrawTelemetry()
    {
        GUI.Box(new Rect(14f, 14f, 350f, 302f), "KHORT'KHAAN // RUN TELEMETRY");
        GUI.Label(new Rect(24f, 38f, 320f, 22f), $"HP: {_stats.currentHealth:0} / {_stats.maxHealth:0}");
        DrawHealthBar(new Rect(24f, 60f, 320f, 12f));
        GUI.Label(new Rect(24f, 80f, 320f, 22f), $"Kills (Plundered): {_stats.Kills}");
        GUI.Label(new Rect(24f, 102f, 320f, 22f), $"KHORT'KHAAN LVL: {_stats.Level}");
        GUI.Label(new Rect(24f, 124f, 320f, 22f),
            $"Damage: {_stats.GetAttackDamage():0.0} ({_stats.damageMultiplier:0.00}x)");
        GUI.Label(new Rect(24f, 146f, 320f, 22f), $"Speed Mult: {_stats.speedMultiplier:0.00}x");
        GUI.Label(new Rect(24f, 168f, 320f, 22f), $"Hunger Overclock: {_stats.HungerOverclockStacks}");

        float dash = _combat != null ? _combat.DashStrikeCooldownRemaining : 0f;
        float shock = _combat != null ? _combat.ShockwaveCooldownRemaining : 0f;
        GUI.Label(new Rect(24f, 190f, 320f, 22f), $"Dash-Strike: {dash:0.0}s  Shockwave: {shock:0.0}s");
        float grab = _combat != null ? _combat.GrabCooldownRemaining : 0f;
        float kineticThrow = _combat != null ? _combat.ThrowCooldownRemaining : 0f;
        GUI.Label(new Rect(24f, 212f, 320f, 22f), $"Grab: {grab:0.0}s  Throw: {kineticThrow:0.0}s");

        string timer = _director != null
            ? _director.RunTimerText
            : $"{Mathf.FloorToInt(_stats.RunTimer / 60f):00}:{Mathf.FloorToInt(_stats.RunTimer % 60f):00}";
        GUI.Label(new Rect(24f, 234f, 320f, 22f), $"RUN TIMER: {timer}");
        GUI.Label(new Rect(24f, 256f, 320f, 22f),
            $"5-MIN TIER: {(_director != null ? _director.EscalationTier : 0)}  |  DIFFICULTY: {(_director != null ? _director.DifficultyTier : 0)}");
        string weaponName = _combat != null ? _combat.EquippedTestWeaponName : "Unavailable";
        GUI.Label(new Rect(24f, 278f, 320f, 22f), $"TEST WEAPON: {weaponName}  |  1-7 / TAB");
    }

    private void DrawHealthBar(Rect rect)
    {
        Texture2D pixel = Texture2D.whiteTexture;
        GUI.color = new Color(0.04f, 0.04f, 0.05f, 0.95f);
        GUI.DrawTexture(rect, pixel);

        float healthRatio = _stats.maxHealth > 0f
            ? Mathf.Clamp01(_stats.currentHealth / _stats.maxHealth)
            : 0f;
        Color healthColor = healthRatio < 0.3f
            ? new Color(0.86f, 0.12f, 0.14f, 1f)
            : new Color(0.23f, 0.82f, 0.48f, 1f);
        if (hpFlashRemaining > 0f)
        {
            float flash = hpFlashRemaining / HpFlashDuration;
            healthColor = Color.Lerp(healthColor, Color.white, flash * 0.9f);
        }

        GUI.color = healthColor;
        GUI.DrawTexture(new Rect(rect.x + 2f, rect.y + 2f, (rect.width - 4f) * healthRatio, rect.height - 4f), pixel);
        GUI.color = Color.white;
    }

    private void DrawDamageVignette()
    {
        if (damageVignetteTexture == null || damageVignetteRemaining <= 0f)
            return;

        float remainingRatio = damageVignetteRemaining / DamageFeedbackDuration;
        float fade = remainingRatio * remainingRatio * (3f - 2f * remainingRatio);
        Color previous = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, damageVignetteStrength * fade);
        GUI.DrawTexture(
            new Rect(0f, 0f, Screen.width, Screen.height),
            damageVignetteTexture,
            ScaleMode.StretchToFill);
        GUI.color = previous;
    }

    private void DrawEscalationBanner()
    {
        if (_director == null || _director.EscalationAlertRemaining <= 0f)
            return;

        float alpha = _director.EscalationAlertProgress;
        Color previous = GUI.color;
        GUI.color = new Color(1f, 0.7f, 0.12f, alpha);
        float width = 460f;
        GUI.Box(
            new Rect((Screen.width - width) * 0.5f, 20f, width, 42f),
            $"5-MINUTE DIFFICULTY SURGE  //  TIER {_director.EscalationTier}");
        GUI.color = previous;
    }

    private void DrawCrosshair()
    {
        float pulse = _combat != null ? _combat.CrosshairPulseStrength : 0f;
        bool hasTarget = _camera != null && _camera.AimTarget != null;
        bool grabReady = _combat != null && _combat.IsGrabTargetInRange;
        float centerX = Screen.width * 0.5f;
        float centerY = Screen.height * 0.5f;
        float rangePulse = grabReady ? (Mathf.Sin(Time.unscaledTime * 8f) + 1f) * 0.75f : 0f;
        float gap = 5f + pulse * 4f + (grabReady ? 2f : 0f) + rangePulse;
        float length = 7f + pulse * 5f + rangePulse;
        const float thickness = 2f;
        Color previousColor = GUI.color;
        GUI.color = grabReady
            ? new Color(0.25f, 1f, 0.7f, 0.95f)
            : hasTarget ? new Color(1f, 0.82f, 0.28f, 0.95f) : new Color(0.9f, 0.96f, 1f, 0.85f);

        Texture2D pixel = Texture2D.whiteTexture;
        GUI.DrawTexture(new Rect(centerX - thickness * 0.5f, centerY - gap - length, thickness, length), pixel);
        GUI.DrawTexture(new Rect(centerX - thickness * 0.5f, centerY + gap, thickness, length), pixel);
        GUI.DrawTexture(new Rect(centerX - gap - length, centerY - thickness * 0.5f, length, thickness), pixel);
        GUI.DrawTexture(new Rect(centerX + gap, centerY - thickness * 0.5f, length, thickness), pixel);
        GUI.DrawTexture(new Rect(centerX - 1f, centerY - 1f, 2f, 2f), pixel);
        GUI.color = previousColor;
    }

    private void HandlePlayerDamage(float amount)
    {
        damageVignetteRemaining = DamageFeedbackDuration;
        damageVignetteStrength = Mathf.Lerp(0.45f, 0.88f, Mathf.Clamp01(amount / 30f));
        hpFlashRemaining = HpFlashDuration;
    }

    private void CreateDamageVignetteTexture()
    {
        const int size = 64;
        damageVignetteTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "Damage Vignette",
            hideFlags = HideFlags.DontSave,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float edgeDistance = Mathf.Min(
                    Mathf.Min(x / (float)(size - 1), 1f - x / (float)(size - 1)),
                    Mathf.Min(y / (float)(size - 1), 1f - y / (float)(size - 1)));
                float edge = Mathf.Clamp01((0.24f - edgeDistance) / 0.24f);
                float alpha = edge * edge * 0.82f;
                pixels[y * size + x] = new Color(0.82f, 0.015f, 0.035f, alpha);
            }
        }

        damageVignetteTexture.SetPixels(pixels);
        damageVignetteTexture.Apply(false, false);
    }

    private void OnDestroy()
    {
        if (_stats != null)
            _stats.OnDamageTaken -= HandlePlayerDamage;
        if (damageVignetteTexture != null)
            Destroy(damageVignetteTexture);
    }
}
