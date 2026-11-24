// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Core.Micro.Psychology
// File: ColonistVisualThoughtEngine.cs
// Purpose: RimWorld-style Micro-Psychology in 3D: Visual 3D Thought Bubbles,
//          Dynamic Social Webs, Bilateral Opinion Exchanges & Mental Break Cascades.
//          0-byte steady-state GC allocation across 60Hz discrete ticks.
// ============================================================================

using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Micro.Mental;

namespace Chimera.Core.Micro.Psychology
{
    /// <summary>
    /// Discrete taxonomy of visible thought bubble icons displayed in 3D world space.
    /// </summary>
    public enum VisualThoughtIconKind : ushort
    {
        None = 0,
        CamaraderieWarmth = 1,
        SubterraneanDread = 2,
        HungerPangs = 3,
        ExhaustionSleep = 4,
        JoyRecreation = 5,
        PainAndInjury = 6,
        SocialAffinity = 7,
        MentalBreakAgitation = 8,
        ShelterSafety = 9
    }

    /// <summary>
    /// Type of interpersonal social interaction exchange between colonists.
    /// </summary>
    public enum SocialInteractionKind : byte
    {
        None = 0,
        FriendlyChitchat = 1,
        DeepConversation = 2,
        SharedAleToast = 3,
        SlightFriction = 4,
        InsultBrawl = 5
    }

    /// <summary>
    /// Unmanaged blittable state tracking a colonist's visual 3D thought bubble.
    /// Pack = 4, 32 bytes exact.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct ColonistVisualThoughtState
    {
        /// <summary>World position of the pawn's head where the thought bubble anchors.</summary>
        public Vector3 HeadAnchorPosition;     // 12 bytes

        /// <summary>Active visible thought icon kind.</summary>
        public VisualThoughtIconKind ActiveIcon;// 2 bytes

        /// <summary>Active mental break kind.</summary>
        public StagedBreakKind BreakState;     // 1 byte

        /// <summary>Flag indicating whether the 3D thought bubble is actively visible (1 = true, 0 = false).</summary>
        public byte IsBubbleVisible;           // 1 byte

        /// <summary>Subjective intensity of the thought [-1.0 = extreme distress, +1.0 = euphoria].</summary>
        public float ThoughtIntensity;         // 4 bytes

        /// <summary>Remaining display duration for the current floating thought bubble in seconds.</summary>
        public float DisplayTimerSeconds;      // 4 bytes

        /// <summary>Bilateral social opinion of the hero / colony leader [-100 to +100].</summary>
        public float OpinionOfHero;            // 4 bytes

        /// <summary>Colonist unique 32-bit local entity id.</summary>
        public uint ColonistId;                // 4 bytes

        public readonly bool IsDistressed => ThoughtIntensity < -0.3f || BreakState != StagedBreakKind.None;
        public readonly bool IsJoyful => ThoughtIntensity > 0.4f;
    }

    /// <summary>
    /// Unmanaged blittable record of a social exchange between two proximal pawns.
    /// Pack = 4, 32 bytes exact.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct SocialInteractionEvent
    {
        public uint InitiatorId;               // 4 bytes
        public uint RecipientId;               // 4 bytes
        public SocialInteractionKind Kind;     // 1 byte
        public byte WasAccepted;               // 1 byte
        private byte _pad0;                    // 1 byte
        private byte _pad1;                    // 1 byte
        public float OpinionDelta;             // 4 bytes
        public float DistanceMeters;           // 4 bytes
        public float SocialBondBonus;          // 4 bytes
        public float InteractionTimestampSec;  // 4 bytes
        private uint _reserved;                // 4 bytes
    }

    /// <summary>
    /// Pure C# Engine evaluating 3D colonist thought bubbles, social interactions,
    /// and mental break behavioral cascades with 0 steady-state heap allocations.
    /// </summary>
    public static class ColonistVisualThoughtEngine
    {
        public const float ThoughtDisplayDurationSeconds = 6.0f;
        public const float SocialInteractionMaxRangeMeters = 4.5f;

        /// <summary>
        /// Creates a default visual thought state for a colonist.
        /// </summary>
        public static ColonistVisualThoughtState CreateDefault(uint colonistId, Vector3 headPos)
        {
            return new ColonistVisualThoughtState
            {
                ColonistId = colonistId,
                HeadAnchorPosition = headPos,
                ActiveIcon = VisualThoughtIconKind.ShelterSafety,
                BreakState = StagedBreakKind.None,
                IsBubbleVisible = 1,
                ThoughtIntensity = 0.5f,
                DisplayTimerSeconds = ThoughtDisplayDurationSeconds,
                OpinionOfHero = 25.0f
            };
        }

        /// <summary>
        /// Updates the visual thought bubble at 60Hz based on continuous mood and needs.
        /// </summary>
        public static void UpdateVisualThoughtState(
            ref ColonistVisualThoughtState state,
            in Vector3 headPosition,
            in PawnNeedTracker needs,
            float currentMoodNormalized,
            StagedBreakKind breakKind,
            float dtSeconds = 1.0f / 60.0f)
        {
            state.HeadAnchorPosition = headPosition;
            state.BreakState = breakKind;
            state.DisplayTimerSeconds -= dtSeconds;

            // Mental break takes absolute visual priority
            if (breakKind != StagedBreakKind.None)
            {
                state.ActiveIcon = VisualThoughtIconKind.MentalBreakAgitation;
                state.ThoughtIntensity = -0.9f;
                state.IsBubbleVisible = 1;
                state.DisplayTimerSeconds = ThoughtDisplayDurationSeconds;
                return;
            }

            // If existing timer expired, evaluate the next most salient need or psychological state
            if (state.DisplayTimerSeconds <= 0.0f)
            {
                state.DisplayTimerSeconds = ThoughtDisplayDurationSeconds;
                state.IsBubbleVisible = 1;

                if (needs.FoodSaturation < 0.25f)
                {
                    state.ActiveIcon = VisualThoughtIconKind.HungerPangs;
                    state.ThoughtIntensity = -0.6f;
                }
                else if (needs.RestEnergy < 0.20f)
                {
                    state.ActiveIcon = VisualThoughtIconKind.ExhaustionSleep;
                    state.ThoughtIntensity = -0.5f;
                }
                else if (needs.SpatialComfort.AcuteClaustrophobiaSeverity > 0.40f)
                {
                    state.ActiveIcon = VisualThoughtIconKind.SubterraneanDread;
                    state.ThoughtIntensity = -0.4f;
                }
                else if (needs.JoyLevel > 0.75f)
                {
                    state.ActiveIcon = VisualThoughtIconKind.JoyRecreation;
                    state.ThoughtIntensity = 0.65f;
                }
                else if (currentMoodNormalized > 0.60f)
                {
                    state.ActiveIcon = VisualThoughtIconKind.CamaraderieWarmth;
                    state.ThoughtIntensity = 0.55f;
                }
                else
                {
                    state.ActiveIcon = VisualThoughtIconKind.ShelterSafety;
                    state.ThoughtIntensity = 0.20f;
                }
            }
        }

        /// <summary>
        /// Evaluates social interaction exchange between two proximate pawns.
        /// Returns true if a social exchange occurred.
        /// </summary>
        public static bool TryEvaluateSocialExchange(
            uint initiatorId,
            uint recipientId,
            in Vector3 posA,
            in Vector3 posB,
            float opinionOfOther,
            bool hasDwarvenAle,
            float currentTimestampSec,
            out SocialInteractionEvent socialEvent)
        {
            socialEvent = default;
            float distance = Vector3.Distance(posA, posB);

            if (distance > SocialInteractionMaxRangeMeters || distance < 0.1f)
                return false;

            socialEvent.InitiatorId = initiatorId;
            socialEvent.RecipientId = recipientId;
            socialEvent.DistanceMeters = distance;
            socialEvent.InteractionTimestampSec = currentTimestampSec;

            if (hasDwarvenAle)
            {
                // Sharing dwarven ale gives high camaraderie toast
                socialEvent.Kind = SocialInteractionKind.SharedAleToast;
                socialEvent.WasAccepted = 1;
                socialEvent.OpinionDelta = 12.0f;
                socialEvent.SocialBondBonus = 0.25f;
                return true;
            }

            if (opinionOfOther >= 20.0f)
            {
                socialEvent.Kind = SocialInteractionKind.DeepConversation;
                socialEvent.WasAccepted = 1;
                socialEvent.OpinionDelta = 5.0f;
                socialEvent.SocialBondBonus = 0.10f;
                return true;
            }

            if (opinionOfOther >= -10.0f)
            {
                socialEvent.Kind = SocialInteractionKind.FriendlyChitchat;
                socialEvent.WasAccepted = 1;
                socialEvent.OpinionDelta = 2.5f;
                socialEvent.SocialBondBonus = 0.05f;
                return true;
            }

            // Negative opinion triggers slight friction
            socialEvent.Kind = SocialInteractionKind.SlightFriction;
            socialEvent.WasAccepted = 0;
            socialEvent.OpinionDelta = -4.0f;
            socialEvent.SocialBondBonus = -0.10f;
            return true;
        }
    }
}
