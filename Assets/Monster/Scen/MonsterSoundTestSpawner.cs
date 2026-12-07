using UnityEngine;
using UnityEngine.SceneManagement;

public static class MonsterSoundTestSpawner
{
    public static MonsterFollowController Spawn(MonsterSoundSet kind, MonsterFollowController template,
        Vector3 position, Transform player)
    {
        if (template == null || player == null) return null;

        MonsterFollowController monster;
        switch (kind)
        {
            case MonsterSoundSet.Gang:
                monster = Object.Instantiate(template, position, Quaternion.identity);
                SceneManager.MoveGameObjectToScene(monster.gameObject, template.gameObject.scene);
                monster.name = "GangB";
                monster.gameObject.SetActive(true);
                if (player.TryGetComponent(out PlayerMeleeAttack melee))
                    monster.ConfigureOpeningHealth(melee.ResolvedDamage);
                monster.BindPlayer(player);
                monster.enabled = true;
                break;
            case MonsterSoundSet.Wildcat:
                monster = WildcatFieldSpawner.SpawnAt(template, position, player);
                break;
            case MonsterSoundSet.Volt:
                monster = GangLieutenantSpawner.Spawn(template, position, player, true);
                break;
            default:
                return null;
        }

        if (monster != null)
        {
            monster.MarkDevelopmentSpawn();
            monster.FootstepMapOverride = GameSoundMap.Garbage;
        }
        return monster;
    }
}
