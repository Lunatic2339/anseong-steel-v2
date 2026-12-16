// Offline copy of the proposed Unity boundary. No device link, Unity scene or output.
using Anseong.Skirmish;
using UnityEngine;

namespace Anseong.Haptics.Preview
{
    public enum Contact : byte { None, Shield, Strike }

    public struct Contacts
    {
        public Contact Left, Right;
        public bool Stop, Pause;
    }

    public static class GamePreview
    {
        // Shoulder and guide offsets are in the calibrated torso frame, in metres.
        // Use the physical controller pose, before IK, scaling, shake or hit-stop.
        public static float LengthMm(Vector3 eye, Quaternion torso, Vector3 shoulder,
            Vector3 guideOffset, Vector3 grip, Quaternion gripRotation, Vector3 knotOffset)
        {
            var guide = eye + torso * (shoulder + guideOffset);
            var knot = grip + gripRotation * knotOffset;
            return Vector3.Distance(guide, knot) * 1000f;
        }

        // Call once per new simulation tick. The receiver also rejects replayed tick IDs.
        public static Contacts Route(bool liveHumanSession, bool finale, SkirmishEvent[] events,
                                     bool inActTransition = false)
        {
            var stop = new Contacts { Stop = true };
            if (!liveHumanSession || finale || events == null) return stop;
            var contacts = new Contacts { Pause = inActTransition };
            foreach (var e in events)
            {
                switch (e.Kind)
                {
                    case SkirmishEventKind.GruntDown:
                    case SkirmishEventKind.Cleared:
                    case SkirmishEventKind.Failed:
                    case SkirmishEventKind.Rebooting:
                    case SkirmishEventKind.SceneRestarted:
                    case SkirmishEventKind.FinaleStarted:
                        return stop;
                    case SkirmishEventKind.ActChanged:
                        contacts.Pause = true;
                        break;
                    case SkirmishEventKind.GruntBlocked:
                    case SkirmishEventKind.GruntPerfectBlock:
                    case SkirmishEventKind.ShellBlocked:
                        contacts.Left = Contact.Shield;
                        break;
                    case SkirmishEventKind.PunchHit: // Both sword and punch.
                        if (!e.LeftPunch) contacts.Right = Contact.Strike;
                        else if (contacts.Left == Contact.None) contacts.Left = Contact.Strike;
                        break;
                    // ShellIntercepted can also be a gunner shot. ShellReflected accompanies
                    // a perfect block. Bounces, scenery and misses do not count as hits.
                }
            }
            return contacts.Pause ? new Contacts { Pause = true } : contacts;
        }
    }
}
