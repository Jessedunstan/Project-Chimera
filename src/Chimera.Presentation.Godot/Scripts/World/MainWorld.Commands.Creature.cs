using Godot;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Command Chat: beasts, lizards, evolution and sky creatures.
/// </summary>
public partial class MainWorld
{
    /// <summary>Chat commands for beasts, lizards, evolution and sky creatures. Returns true when the verb was one of them.</summary>
    private bool TryHandleCreatureCommand(string verb, string[] parts)
    {
        switch (verb)
        {
            case "/beast":
            case "/beasts":
                HandleBeastCommand(parts);
                break;

            case "/lizard":
            case "lizard":
                HandleLizardCommand(parts);
                break;

            case "/evo":
            case "evo":
                HandleEvoCommand(parts);
                break;

            case "/anatomy":
            case "/bite":
                TryHandleAnatomyCommand(verb, parts);
                break;

            case "/sky":
                _cloudRenderer?.SetCloudLayer(108.0f, 38.0f);
                if (_skyCreatureEngine.CreatureCount > 0)
                {
                    _mountedSkyCreatureId = 0;
                    _skyCreatureEngine.TryMountRider(0, true);
                    var deckPos = _skyCreatureEngine.Creatures[0].DorsalDeckAnchor;
                    TeleportHero(new Vector3(deckPos.X, deckPos.Y, deckPos.Z));
                    SetRidingThirdPersonCamera(true);
                }
                _commandChat?.AddLogMessage($"[color=#80e5ff]☁️ Sky Archipelago:[/color] Mounted SkyLeviathan Nomad Deck above cloud sea (108m). Sky Nomads 2000-yr outsiders w/ sky-stone craft: [b]{_chronicleGenerator?.OutsidersWithSkyTechCount ?? 0}[/b].");
                break;

            case "/mount":
                if (_mountedSkyCreatureId >= 0)
                {
                    _skyCreatureEngine.TryMountRider(_mountedSkyCreatureId, false);
                    _mountedSkyCreatureId = -1;
                    SetRidingThirdPersonCamera(false);
                    _commandChat?.AddLogMessage("[color=#ffd54f]🦅 Dismounted sky creature (1st-person camera).[/color]");
                }
                else
                {
                    var hPos = _cameraController?.HeroPosition ?? Vector3.Zero;
                    int nearestId = _skyCreatureEngine.FindNearestCreature(new SVector3(hPos.X, hPos.Y, hPos.Z), maxRadiusM: 120.0f);
                    if (nearestId < 0 && _skyCreatureEngine.CreatureCount > 0) nearestId = 0;
                    if (nearestId >= 0)
                    {
                        _mountedSkyCreatureId = nearestId;
                        _skyCreatureEngine.TryMountRider(nearestId, true);
                        SetRidingThirdPersonCamera(true);
                        var kind = _skyCreatureEngine.Creatures[nearestId].Kind;
                        _commandChat?.AddLogMessage($"[color=#80e5ff]🦅 Mounted {kind} #{nearestId} (3rd-person camera)![/color]");
                    }
                }
                break;

            default:
                return false;
        }

        return true;
    }
}
