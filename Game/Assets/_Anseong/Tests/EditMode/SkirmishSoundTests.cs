using System;
using System.Collections.Generic;
using Anseong.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace Anseong.Tests
{
    public class SkirmishSoundTests
    {
        [Test]
        public void 관제실_네_대기점에서는_환풍기만_영상_음량과_독립적이다()
        {
            var go = new GameObject("Dispatch room");
            var fan = AudioClip.Create("fan", 44100, 1, 44100, false);
            try
            {
                var cinema = go.AddComponent<CinemaStage>();
                typeof(CinemaStage).GetMethod("Awake", System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic).Invoke(cinema, null);
                var sound = go.AddComponent<SkirmishSound>();
                sound.ambience.clips = new[] { fan };
                var s = SkirmishSettings.BossAct1OnMap();
                s.singlePlayer = s.intro = true;
                var st = new SkirmishSession(s).State;
                st.phase = SkirmishPhase.Fighting;
                st.stage = SceneStage.Entrance;
                foreach (float at in new[] { 24f, 31.51f, 33.62f, 36.25f, DispatchSequence.HoldAt, 42f })
                {
                    st.stageTimer = SkirmishSettings.IntroLead + at;
                    sound.Show(st, s, null, SkirmishSeat.Mech, .02f);
                    var loop = go.transform.Find("Sound Ambience").GetComponent<AudioSource>();
                    Assert.AreSame(fan, loop.clip);
                    Assert.IsTrue(loop.loop && loop.volume > 0 && !loop.ignoreListenerPause);
                    foreach (var src in go.GetComponentsInChildren<AudioSource>())
                        Assert.AreEqual(src == loop && at > 24 && at < 42, src.ignoreListenerVolume);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                UnityEngine.Object.DestroyImmediate(fan);
            }
        }

        [Test]
        public void EveryEventKindPlaysWithoutError()
        {
            var go = new GameObject("Sound test");
            try
            {
                var sound = go.AddComponent<SkirmishSound>();
                var clip = AudioClip.Create("beep", 4410, 1, 44100, false);
                sound.block = new SkirmishSound.Cue { clips = new[] { clip } };
                sound.heliRotor = new SkirmishSound.Cue { clips = new[] { clip } };
                var settings = SkirmishSettings.BossAct1At(Vector3.zero, 0f);
                var session = new SkirmishSession(settings);
                var events = new List<SkirmishEvent>();
                foreach (SkirmishEventKind kind in Enum.GetValues(typeof(SkirmishEventKind)))
                    events.Add(new SkirmishEvent { Kind = kind, Id = 1, From = Vector3.one, To = Vector3.up });
                Assert.DoesNotThrow(() => sound.Show(session.State, settings, events, SkirmishSeat.Mech, 0.02f));
                Assert.DoesNotThrow(() => sound.Show(session.State, settings, events, SkirmishSeat.Gunner, 0.02f));
                Assert.DoesNotThrow(() => sound.Show(session.State, settings, null, SkirmishSeat.Gunner, 0.02f));
                // 한 번 나는 소리 20개와 계속 나는 소리 6개가 만들어진다(음악의 겹은 꽂은 만큼 더).
                Assert.AreEqual(26, go.GetComponentsInChildren<AudioSource>(true).Length);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }
    }
}
