using System;
using Anseong.Haptics.Preview;
using Anseong.Skirmish;
using UnityEngine;

static class CheckGame
{
    static int count;
    static void Expect(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        count++;
    }
    static SkirmishEvent E(SkirmishEventKind k, bool left = false)
        => new SkirmishEvent { Kind = k, LeftPunch = left };

    static void Check(Contact l, Contact r, params SkirmishEvent[] events)
    {
        var result = GamePreview.Route(true, false, events);
        Expect(!result.Stop && result.Left == l && result.Right == r, "event routing");
        // Replay these exact pairs with the native model.
        Console.WriteLine("{0} {1}", (int)result.Left, (int)result.Right);
    }
    static void Main()
    {
        var eye = new Vector3(1,2,3);
        var shoulder = new Vector3(-.2f,-.25f,0);
        var offset = new Vector3(0,.05f,0);
        var knot = new Vector3(0,0,-.03f);
        var grip = new Vector3(.8f,1.8f,3.63f);
        float length = GamePreview.LengthMm(eye, Quaternion.identity, shoulder, offset, grip, Quaternion.identity, knot);
        Expect(Math.Abs(length-600) < .01, "guide and knot");
        float rotated = GamePreview.LengthMm(eye, new Quaternion(0,1,0,0), shoulder, offset,
            new Vector3(1.2f,1.8f,2.37f), new Quaternion(0,1,0,0), knot);
        Expect(Math.Abs(rotated-length) < .01, "body rotates with rig");
        var hit = E(SkirmishEventKind.PunchHit);
        var left = E(SkirmishEventKind.PunchHit, true);
        var block = E(SkirmishEventKind.GruntBlocked);
        Check(Contact.None, Contact.None);
        Check(Contact.None, Contact.Strike, hit, hit);
        Check(Contact.Strike, Contact.None, left);
        Check(Contact.Shield, Contact.None, block);
        Check(Contact.Shield, Contact.None, E(SkirmishEventKind.ShellBlocked));
        Check(Contact.Shield, Contact.None, E(SkirmishEventKind.GruntPerfectBlock), E(SkirmishEventKind.ShellReflected));
        Check(Contact.Shield, Contact.Strike, block, hit);
        Check(Contact.Shield, Contact.None, left, block);
        Check(Contact.None, Contact.None, E(SkirmishEventKind.PunchBounced), E(SkirmishEventKind.ShellIntercepted),
            E(SkirmishEventKind.WreckHit), E(SkirmishEventKind.MechHit), E(SkirmishEventKind.GruntWhiffed));
        Expect(GamePreview.Route(false, false, new[]{hit}).Stop, "not a live human");
        Expect(GamePreview.Route(true, true, new[]{hit}).Stop, "ambiguous finale");
        Expect(GamePreview.Route(true, false, new[]{hit, E(SkirmishEventKind.Failed)}).Stop, "stop wins");
        var change = E(SkirmishEventKind.ActChanged);
        var next = GamePreview.Route(true, false, new[]{change,hit});
        Expect(next.Pause && !next.Stop && next.Right == Contact.None, "keep tracking across act change");
        Expect(GamePreview.Route(true, false, new[]{change, E(SkirmishEventKind.Failed)}).Stop, "stop over pause");
        Console.Error.WriteLine("Game checks passed: {0}", count);
    }
}
