using System.Collections.Generic;
using UnityEngine;

namespace LaneFight.UnityClient
{
    /// <summary>
    /// Renders the match with primitives: one capsule per hero, a billboarded
    /// health bar above it, a white flash plus a small scale punch when the hero
    /// takes damage, and hidden visuals for dead heroes. Remote heroes come from
    /// interpolated snapshots, the local hero from prediction.
    /// </summary>
    public sealed class LaneFightArenaView : MonoBehaviour
    {
        private static readonly Color TeamAColor = new Color(0.25f, 0.55f, 1f);
        private static readonly Color TeamBColor = new Color(1f, 0.35f, 0.3f);
        private static readonly Color BarBackgroundColor = new Color(0.05f, 0.06f, 0.08f);
        private static readonly Color BarLowColor = new Color(0.9f, 0.15f, 0.1f);
        private static readonly Color BarHighColor = new Color(0.3f, 0.9f, 0.35f);
        private static readonly Color HitColor = Color.white;
        private static readonly Vector3 HeroScale = new Vector3(0.9f, 1f, 0.9f);

        /// <summary>Marker scale for the hero this process controls.</summary>
        private const float LocalHeroMarker = 1.25f;

        /// <summary>Extra capsule scale at the start of a hit flash.</summary>
        private const float FlashPunch = 0.12f;

        /// <summary>Height of the health bar above the capsule.</summary>
        private const float BarHeight = 1.6f;

        private readonly Dictionary<int, HeroVisual> _heroes = new Dictionary<int, HeroVisual>();

        private Transform _arenaRoot;
        private Camera _camera;
        private Material _barBackgroundMaterial;

        private void Awake()
        {
            ConfigureCamera();
            _camera = Camera.main;
            BuildArena();
        }

        private void Update()
        {
            LaneFightGame game = LaneFightGame.Instance;
            int count = game != null ? game.RenderHeroCount : 0;

            if (count == 0)
            {
                SetAllVisible(false);
                return;
            }

            SetAllVisible(false);

            for (int i = 0; i < count; i++)
            {
                if (!game.TryGetRenderHero(i, out HeroView hero))
                {
                    continue;
                }

                DrawHero(game, hero);
            }
        }

        private void DrawHero(LaneFightGame game, HeroView hero)
        {
            HeroVisual visual = GetOrCreate(hero.Id, hero.Team);

            visual.Root.position = new Vector3(hero.Position.X, 1f, hero.Position.Y);
            visual.Root.gameObject.SetActive(hero.IsAlive);

            if (!hero.IsAlive)
            {
                return;
            }

            float flash = game.GetFlashRemaining(hero.Id);
            float flashRatio = flash > 0f ? flash / LaneFightGame.DamageFlashDuration : 0f;

            Vector3 baseScale = HeroScale * (hero.Id == game.LocalPlayerId ? LocalHeroMarker : 1f);
            visual.Capsule.localScale = baseScale * (1f + (FlashPunch * flashRatio));
            visual.CapsuleMaterial.color = Color.Lerp(visual.BaseColor, HitColor, flashRatio);

            float maxHealth = game.Config.HeroMaxHealth;
            float fraction = maxHealth > 0f ? Mathf.Clamp01(hero.Health / maxHealth) : 0f;

            if (_camera != null)
            {
                // Billboard the bar so the fixed chase camera always reads it.
                visual.Bar.rotation = _camera.transform.rotation;
            }

            visual.BarFill.localScale = new Vector3(fraction, 0.1f, 0.03f);
            visual.BarFill.localPosition = new Vector3(-(1f - fraction) * 0.5f, 0f, -0.03f);
            visual.BarFillMaterial.color = Color.Lerp(BarLowColor, BarHighColor, fraction);
        }

        private static void ConfigureCamera()
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                GameObject go = new GameObject("LaneFight Camera");
                camera = go.AddComponent<Camera>();
                camera.tag = "MainCamera";
            }

            camera.transform.position = new Vector3(0f, 24f, -20f);
            camera.transform.rotation = Quaternion.Euler(52f, 0f, 0f);
            camera.fieldOfView = 60f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.04f, 0.05f, 0.08f);
        }

        private void BuildArena()
        {
            if (_arenaRoot != null)
            {
                return;
            }

            GameObject root = new GameObject("LaneFight Arena");
            _arenaRoot = root.transform;

            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.SetParent(_arenaRoot, false);

            // The simulation arena is 40 x 24 units (half extents 20 x 12); Unity's
            // plane primitive is 10 x 10 units.
            ground.transform.localScale = new Vector3(4f, 1f, 2.4f);
            ApplyColor(ground, new Color(0.16f, 0.18f, 0.22f));

            _barBackgroundMaterial = CreateMaterial(BarBackgroundColor);
        }

        private HeroVisual GetOrCreate(int id, int team)
        {
            if (_heroes.TryGetValue(id, out HeroVisual existing))
            {
                return existing;
            }

            GameObject root = new GameObject("Hero " + id);
            root.transform.SetParent(_arenaRoot, false);

            GameObject capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            capsule.name = "Body";
            capsule.transform.SetParent(root.transform, false);
            capsule.transform.localScale = HeroScale;
            RemoveCollider(capsule);

            Color baseColor = team == 0 ? TeamAColor : TeamBColor;
            Material capsuleMaterial = CreateMaterial(baseColor);
            capsule.GetComponent<Renderer>().material = capsuleMaterial;

            GameObject bar = new GameObject("Health Bar");
            bar.transform.SetParent(root.transform, false);
            bar.transform.localPosition = new Vector3(0f, BarHeight, 0f);

            GameObject background = GameObject.CreatePrimitive(PrimitiveType.Cube);
            background.name = "Background";
            background.transform.SetParent(bar.transform, false);
            background.transform.localScale = new Vector3(1f, 0.14f, 0.04f);
            RemoveCollider(background);
            background.GetComponent<Renderer>().material = _barBackgroundMaterial;

            GameObject fill = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fill.name = "Fill";
            fill.transform.SetParent(bar.transform, false);
            fill.transform.localScale = new Vector3(1f, 0.1f, 0.03f);
            fill.transform.localPosition = new Vector3(0f, 0f, -0.03f);
            RemoveCollider(fill);

            Material fillMaterial = CreateMaterial(BarHighColor);
            fill.GetComponent<Renderer>().material = fillMaterial;

            HeroVisual visual = new HeroVisual(
                root.transform,
                capsule.transform,
                bar.transform,
                fill.transform,
                capsuleMaterial,
                fillMaterial,
                baseColor);

            _heroes.Add(id, visual);
            return visual;
        }

        private void SetAllVisible(bool visible)
        {
            foreach (KeyValuePair<int, HeroVisual> hero in _heroes)
            {
                hero.Value.Root.gameObject.SetActive(visible);
            }
        }

        private static void RemoveCollider(GameObject target)
        {
            Collider collider = target.GetComponent<Collider>();
            if (collider != null)
            {
                Destroy(collider);
            }
        }

        private static Material CreateMaterial(Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                shader = Shader.Find("Standard");
            }

            Material material = new Material(shader);
            material.color = color;
            return material;
        }

        private static void ApplyColor(GameObject target, Color color)
        {
            Renderer renderer = target.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.material.color = color;
            }
        }

        /// <summary>Per-hero objects and the two materials the view tints each frame.</summary>
        private sealed class HeroVisual
        {
            public HeroVisual(
                Transform root,
                Transform capsule,
                Transform bar,
                Transform barFill,
                Material capsuleMaterial,
                Material barFillMaterial,
                Color baseColor)
            {
                Root = root;
                Capsule = capsule;
                Bar = bar;
                BarFill = barFill;
                CapsuleMaterial = capsuleMaterial;
                BarFillMaterial = barFillMaterial;
                BaseColor = baseColor;
            }

            public Transform Root { get; }

            public Transform Capsule { get; }

            public Transform Bar { get; }

            public Transform BarFill { get; }

            public Material CapsuleMaterial { get; }

            public Material BarFillMaterial { get; }

            public Color BaseColor { get; }
        }
    }
}
