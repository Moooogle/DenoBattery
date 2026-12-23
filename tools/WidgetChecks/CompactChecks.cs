using DenoBattery;
using SkiaSharp;

static class CompactChecks
{
    public static void Run(Action<bool,string> check, bool preview)
    {
        const string folder = "obj/compact";
        if (preview) Directory.CreateDirectory(folder);
        var cn = UiText.For(Language.Chinese);
        var en = UiText.For(Language.English);
        var devices = WidgetState.Demo(0);
        var two = WidgetState.From(devices[..2],[]);
        var three = WidgetState.From(devices,[]);
        var pads = WidgetState.From([..devices,
            new("xinput:1","",DeviceKind.Gamepad,null,Band:ChargeBand.Low),
            new("xinput:4","",DeviceKind.Gamepad,null,Band:ChargeBand.Full)],[]);
        var cached = WidgetState.From([devices[0] with {Percent=100,Estimated=true},
            devices[1] with {Percent=0,Age=ReadingAge.Historical},
            devices[2] with {Percent=null,Connection=Connection.Bluetooth}],[]);
        var missing = WidgetState.From([devices[0] with {Percent=null}, InputIdentity.BuiltIn],[]);
        check(WidgetArtwork.CompactStatus(missing.Rows[0],cn,false) == "—" &&
            WidgetArtwork.CompactStatus(missing.Rows[1],en,false) == "Built-in" &&
            WidgetArtwork.CompactStatus(pads.Rows[3],en,false) == "Low","紧凑模式区分未知、内置和手柄电量档位");
        check(WidgetLayout.Anchor(978,376,224,0,1366)==1130 &&
            WidgetLayout.Anchor(1130,224,376,0,1366)==978 &&
            WidgetLayout.Anchor(-1908,376,224,-1920,0)==-1908 &&
            WidgetLayout.Anchor(713,259,96,0,984)==876, "切换大小保持最近的桌面边距，兼容负坐标");
        foreach (var skin in Enum.GetValues<WidgetSkin>())
        {
            using var actor = new Companion(skin);
            foreach (var (name,state,ui) in new[] {
                ("Two",two,cn), ("Three",three,cn), ("Pads",pads,en), ("Cached",cached,cn),
                ("Missing",missing,en), ("Low",WidgetState.From(WidgetState.Demo(1),[]),cn)})
            {
                var layout = new WidgetLayout(true,state.Rows.Length);
                var tips = new List<WidgetArtwork.NameTip>();
                using var panel = WidgetArtwork.CompactPanel(state,false,false,ui,tips,skin);
                check(panel.Width==224 && panel.Height==96+28*(state.Rows.Length-2) &&
                    tips.Count==state.Rows.Length && tips.Last().Bounds.Bottom<=panel.Height &&
                    layout.OnHead(174,layout.Height-65) && !layout.OnHead(115,45) &&
                    !layout.OnHead(281,53), $"{skin} {name} · 行数、尺寸和摸头位置");
                if (name=="Cached") check(tips[0].Text.Contains("~100%") &&
                    tips[1].Text.Contains("上次") && tips[2].Text.Contains("蓝牙"), "保留估算、历史及连接信息");
                using var canvas = new SKCanvas(panel);
                actor.SetMood(state.Mood,0);
                actor.Draw(canvas,800,layout,-1000,-1000);
                canvas.Flush();
                check(panel.GetPixel(175,layout.Height-64).Alpha>180 && panel.GetPixel(1,1).Alpha==0,
                    $"{skin} {name} · 透明边缘和角色区域");
                void Save(string suffix)
                {
                    if (!preview) return;
                    using var png = panel.Encode(SKEncodedImageFormat.Png,100);
                    File.WriteAllBytes($"{folder}/{skin}-{name}{suffix}.png",png.ToArray());
                }
                Save("");
                if (name=="Two")
                {
                    var hover = new NameHover();
                    check(hover.Update(tips,110,43,0)==null &&
                        hover.Update(tips,110,43,405)?.Text.Contains("ATK Zero")==true &&
                        hover.Update(tips,110,71,406)==null, "停留显示型号，换行重置");
                    WidgetArtwork.CompactTip(canvas,tips[0],layout.Height);
                    canvas.Flush();
                    Save("-hover");
                }
            }
            using var frame = new SKBitmap(224,96);
            using var view = new SKCanvas(frame);
            var small = new WidgetLayout(true,2);
            actor.SetMood(Mood.Normal,1000);
            byte[] Draw(long time, int x)
            {
                view.Clear(SKColors.Transparent);
                actor.Draw(view,time,small,x,34);
                view.Flush();
                return frame.Bytes;
            }
            check(!Draw(1000,40).SequenceEqual(Draw(1080,219)), $"{skin} 紧凑模式视线跟随");
            actor.Pat(1200);
            check(!Draw(1200,174).SequenceEqual(Draw(1700,174)) &&
                actor.Advance(1700,false).Clip==ActionClip.Pat,$"{skin} 紧凑模式摸头动画");
            actor.SetMood(Mood.Low,2000);
            Draw(2800,-1000);
            check(actor.Advance(2900,false).Clip==ActionClip.Low, $"{skin} 紧凑模式低电量提醒");
        }
    }
}
