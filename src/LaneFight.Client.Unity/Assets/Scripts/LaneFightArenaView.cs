using System.Collections.Generic;
using LaneFight.Core.Snapshots;
using UnityEngine;

namespace LaneFight.UnityClient
{
    /// <summary>
    /// Renders the newest authoritative snapshot with primitives. M3 replaces
    /// this with interpolated movement, hero models and team-coloured VFX.
    /// </summary>
    public sealed class LaneFightArenaView : MonoBehaviour
    {
        private static readonly Color TeamAColor = new Color(0.25f, 0.55f, 1f);
        private static readonly Color TeamBColor = new Color(1f, 0.35f, 0.3f);
        private static readonly Vector3 HeroScale = new Vector3(0.9f, 1f, 0.9f);

        /// <summary>Marker scale for the hero this process controls.</summary>
        private const float LocalHeroMarker = 1.25f;

        private readonly Dictionary<int, Transform> _heroes = new Dictionary<int, Transform>();

        private Transform _arenaRoot;
        private Material _teamAMaterial;
        private Material _teamBMaterial;

        private void Awake()
        {
            ConfigureCamera();
            BuildArena();
        }

        private void Update()
        {
            LaneFightGame game = LaneFightGame.Instance;
            MatchSnapshot snapshot = game != null ? game.LatestSnapshot : null;

            if (snapshot == null)
            {
                SetAllVisible(false);
                return;
            }

            for (int i = 0; i < snapshot.Heroes.Length; i++)
            {
                HeroSnapshot hero = snapshot.Heroes[i];
                Transform visual = GetOrCreate(hero);
                visual.position = new Vector3(hero.Position.X, 1f, hero.Position.Y);
                visual.localScale = hero.Id == game.LocalPlayerId ? HeroScale * LocalHeroMarker : HeroScale;
                visual.gameObject.SetActive(hero.Health > 0f);
            }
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

            _teamAMaterial = CreateMaterial(TeamAColor);
            _teamBMaterial = CreateMaterial(TeamBColor);
        }

        private Transform GetOrCreate(HeroSnapshot hero)
        {
            if (_heroes.TryGetValue(hero.Id, out Transform existing))
            {
                return existing;
            }

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = "Hero " + hero.Id;
            go.transform.SetParent(_arenaRoot, false);
            go.transform.localScale = HeroScale;

            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                Destroy(collider);
            }

            Renderer renderer = go.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = hero.Team == 0 ? _teamAMaterial : _teamBMaterial;
            }

            _heroes.Add(hero.Id, go.transform);
            return go.transform;
        }

        private void SetAllVisible(bool visible)
        {
            foreach (KeyValuePair<int, Transform> hero in _heroes)
            {
                hero.Value.gameObject.SetActive(visible);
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
    }
}
