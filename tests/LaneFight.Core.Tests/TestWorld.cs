using LaneFight.Core.Math;
using LaneFight.Core.Simulation;

namespace LaneFight.Core.Tests;

internal static class TestWorld
{
    public static MatchConfig CreateConfig(int heroesPerTeam = 2)
    {
        return new MatchConfig
        {
            Teams = 2,
            HeroesPerTeam = heroesPerTeam,
            ArenaHalfWidth = 20f,
            ArenaHalfHeight = 12f,
            HeroMoveSpeed = 6f,
            HeroMaxHealth = 100f,
            BasicAttackRange = 5f,
            BasicAttackDamage = 10f,
            BasicAttackCooldown = 0.5f,
            SpawnSpacing = 2f
        };
    }

    public static MatchConfig CloseRangeConfig(int heroesPerTeam = 1)
    {
        MatchConfig config = CreateConfig(heroesPerTeam);
        config.ArenaHalfWidth = 4f;
        config.ArenaHalfHeight = 4f;
        return config;
    }

    public static PlayerInput[] ScriptedInputs(int tick, int heroCount)
    {
        PlayerInput[] inputs = new PlayerInput[heroCount];
        for (int i = 0; i < heroCount; i++)
        {
            float x = ((tick + (i * 7)) % 5) - 2f;
            float y = (((tick / 3) + (i * 3)) % 5) - 2f;
            InputButtons buttons = (tick + i) % 20 == 0 ? InputButtons.BasicAttack : InputButtons.None;
            inputs[i] = new PlayerInput(i, new Vec2(x, y), buttons);
        }

        return inputs;
    }
}
