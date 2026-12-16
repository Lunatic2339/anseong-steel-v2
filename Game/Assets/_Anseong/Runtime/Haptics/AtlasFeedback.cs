using System;
using System.IO;
using Anseong.Skirmish;

namespace Anseong.Haptics
{
    // Game intent only. No PWM values, winding, force calibration or motor command.
    public enum AtlasContact { None, Shield, Sword, LeftPunch, RightPunch }

    public sealed class AtlasFeedback : IDisposable
    {
        public static AtlasContact Read(FoundryDuel duel, bool human, bool freshStrike, bool leftPunch)
        {
            if (!human || duel == null || duel.Finished || duel.Finishing || duel.Clip == "fall")
                return AtlasContact.None;
            // Counter() switches to break on the same tick as the final sword impact.
            if (freshStrike && duel.SwordCounter) return AtlasContact.Sword;
            if (duel.Forced) return AtlasContact.None;
            if (duel.Blocked) return AtlasContact.Shield;
            if (duel.Act == 2 && freshStrike && duel.Countered && duel.PunchCount > 0)
                return leftPunch ? AtlasContact.LeftPunch : AtlasContact.RightPunch;
            return AtlasContact.None;
        }

        public static bool Left(AtlasContact kind) => kind == AtlasContact.Shield || kind == AtlasContact.LeftPunch;
        public static int Duration(AtlasContact kind) => kind == AtlasContact.None ? 0 : kind == AtlasContact.Shield ? 120 : 90;

        // R8 separates a contact from a resistance request. The game still gives
        // instant controller feedback for a second fast hit with the same hand.
        public sealed class Gate
        {
            readonly long[] next = new long[2];
            long lastFrame = -1;
            public bool Accept(long frame, long ms, AtlasContact contact)
            {
                if (frame <= lastFrame || ms < 0 || contact == AtlasContact.None) return false;
                lastFrame = frame;
                int side = Left(contact) ? 0 : 1;
                if (ms < next[side]) return false;
                next[side] = ms + 260;
                return true;
            }
        }

        readonly Gate gate = new Gate();
        readonly AtlasSensor left, right;
        long id;
        bool paused, ended;
        long nextPose;
        int leftMm, rightMm;
        public static AtlasFeedback Open()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-atlasMonitor") < 0) return null;
            try { return new AtlasFeedback(Environment.GetEnvironmentVariable("ATLAS_REPORT")); }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[ATLAS] Sensor monitor unavailable: " + e.GetType().Name);
                return null;
            }
        }

        public AtlasFeedback(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !Path.IsPathRooted(folder) || !Directory.Exists(folder))
                throw new DirectoryNotFoundException();
            left = new AtlasSensor('L', folder);
            try { right = new AtlasSensor('R', folder); }
            catch { left.Dispose(); throw; }
        }

        static int Mm(float metres) => metres >= .05f && metres <= 1.5f ? (int)Math.Round(metres * 1000) : 0;

        public void Pose(float l, float r)
        {
            leftMm = Mm(l);
            rightMm = Mm(r);
        }

        // The controller distances here are not proof of spool position or cable tension.
        public void Calibration(int step, float l, float r)
        {
            paused = ended = false;
            Pose(l,r);
            Both(step == 0 ? "Reach" : "Guard");
        }

        void Both(string reason)
        {
            ++id;
            left.Mark(id, reason, leftMm, 0);
            right.Mark(id, reason, rightMm, 0);
        }

        public void End()
        {
            if (ended) return;
            ended = paused = true;
            leftMm = rightMm = 0;
            Both("EndHold");
        }

        public void Pause()
        {
            leftMm = rightMm = 0;
            if (!paused) Both("Pause");
            paused = true;
        }

        public void Contact(AtlasContact contact, long frame)
        {
            if (ended) return;
            if (leftMm == 0 || rightMm == 0) { Pause(); return; }
            paused = false;
            long now = AtlasSensor.Now;
            bool pose = now >= nextPose;
            if (!pose && contact == AtlasContact.None) return;
            if (pose) nextPose = now + 15;
            ++id;
            bool accept = gate.Accept(frame, now, contact);
            void Route(AtlasSensor sensor, bool isLeft, int mm)
            {
                if (contact != AtlasContact.None && isLeft == Left(contact))
                    sensor.Mark(id, contact.ToString(), mm, accept ? Duration(contact) : 0);
                else if (pose) sensor.Mark(id, "Pose", mm, 0);
            }
            Route(left,true,leftMm);
            Route(right,false,rightMm);
        }

        public void Dispose()
        {
            End();
            left.Dispose();
            right.Dispose();
        }
    }
}
