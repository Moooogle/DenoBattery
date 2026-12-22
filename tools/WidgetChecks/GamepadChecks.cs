using DenoBattery;
using System.Runtime.InteropServices;

static class GamepadChecks
{
    public static void Run(Action<bool,string> check)
    {
        static BatteryDevice? Pad(uint i, byte type, byte level, uint error = 0) =>
            Gamepads.Decode(i,error,new(){Type=type,Level=level});
        var zh = UiText.For(Language.Chinese);
        var en = UiText.For(Language.English);
        var pads = Enumerable.Range(0,4).Select(i => Pad((uint)i,(byte)(2+i%2),(byte)i)!).ToArray();
        check(Marshal.SizeOf<Gamepads.Battery>() == 2 && Pad(0,0,0) == null && Pad(1,2,0,1167) == null &&
            Pad(4,2,3) == null && Pad(0,4,1) == null, "手柄断开、API 失败和越界槽位不出现在面板上");
        check(pads.All(p => p.Online && p.Percent == null) &&
            pads.Select(p => p.Band).SequenceEqual(new ChargeBand?[]{ChargeBand.Empty,ChargeBand.Low,ChargeBand.Medium,ChargeBand.Full}) &&
            zh.Description(pads[1]) == "手柄 2 · 电量低" && en.Description(pads[3]) == "Gamepad 4 · Full",
            "XInput 两种电池的四档电量按原值显示，不折算百分比");
        var state = WidgetState.From([..WidgetState.Demo(0),..pads.Reverse()],[]);
        using var panel = WidgetArtwork.Render(state,false,false,ui:en);
        check(state.Rows.Length == 7 && state.Rows.Skip(3).SequenceEqual(pads) && state.OnlineCount == 7 &&
            state.Mood == Mood.Low && panel.Height == WidgetArtwork.TwoRowHeight + 5*34 &&
            panel.GetPixel(41,183+6*34).Alpha > 200, "四个手柄与键鼠耳机同屏，末行完整，低电量提示生效");
        var history = new ReadingHistory();
        history.Merge(pads,0);
        check(WidgetState.From(history.Merge([],1),pads).Rows.Length == 2 &&
            WidgetState.From([pads[3]],pads).Mood == Mood.Normal &&
            WidgetState.From([Pad(0,2,3)!],pads).Mood == Mood.Normal,
            "断开收起手柄行，换手柄不继承电量或误报恢复");
        check(Pad(0,1,3) is {Connection:Connection.Wired,Band:null,Online:true} &&
            Pad(1,255,0) is {Band:null,Online:true} && Pad(2,3,255) is {Band:null} &&
            WidgetState.From([Pad(2,3,255)!],[]).Mood == Mood.Unknown, "有线、未知电池和非法档位只显示连接状态");
        var report = FeedbackReport.Build(pads,[]);
        check(report.Split("panel Gamepad").Length == 5 && report.Contains("Current Low") &&
            !report.Contains("xinput:"),"手柄诊断按行标记，不上传槽位标识");
    }
}
