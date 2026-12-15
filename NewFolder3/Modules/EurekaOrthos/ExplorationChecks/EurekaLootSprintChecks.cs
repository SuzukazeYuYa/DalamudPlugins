using DeepDungeon.Fsd.Core.EurekaOrthos;

internal static class EurekaLootSprintChecks
{
    internal static int Run()
    {
        int checks = 0;
        void Check(bool value, string why) { checks++; if (!value) throw new Exception(why); }
        var sprint = new EurekaLootSprintPolicy();
        bool Try(long t,long g=1) => sprint.MayAttempt(t,g,true,true,false,false,false,false,false);
        for (int i=0; i<7; ++i)
            Check(!sprint.MayAttempt(100,1,i!=0,i!=1,i==2,i==3,i==4,i==5,i==6), "passage sprint guard " + i);
        Check(Try(100),"passage open even without a long chest route");
        sprint.Record(1,100,false);
        Check(!Try(2099) && Try(2100),"rejected attempts back off before retrying");
        sprint.Record(1,2100,true);
        Check(!Try(5000) && Try(5000,2),"one successful sprint per floor");

        var watch = new EurekaWorkStall();
        var point = new System.Numerics.Vector3(-238.6f,-7f,364.4f);
        for(int i=0; i<23; i++) Check(!watch.Update(point,true,.25f,6),"short pause");
        Check(watch.Update(point,true,.25f,6),"U56 unreachable chest at 115m");
        Check(!watch.Update(point,false,.25f,6),"combat, hazard or lost ownership resets timer");
        for(int i=0; i<80; ++i)
            Check(!watch.Update(point + new System.Numerics.Vector3(i*.1f,0,0),true,.25f,6),"real progress");
        for(int i=0; i<39; ++i) Check(!watch.Update(point,true,.25f,10),"allow fresh evidence");
        Check(watch.Update(point,true,.25f,10),"U41 blind dwell without fresh evidence");
        return checks;
    }
}
