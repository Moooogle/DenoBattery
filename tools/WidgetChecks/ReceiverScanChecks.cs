using DenoBattery;

static partial class UsbChecks
{
    static void ReceiverScanChecks(Action<bool,string> check)
    {
        // These fixtures retain the collection sizes, not the user's instance
        // paths. Model names and success replies below are independent controls.
        const string green = "2B89:0043", vgn = "391D:1A37", compx = "25A7:FA70",
            aula = "1A2C:7FFF", keyboard = "0C45:FEFE", hsMouse = "1EA7:0064";
        string Parent(string code) => @"USB\VID_" + code.Replace(":","&PID_") + @"\fixture";
        string Row(string code) => "usb:" + Parent(code);
        DeviceReader.ReceiverInventory Make(params string[] codes)
        {
            var inventory = new DeviceReader.ReceiverInventory([InputIdentity.BuiltIn]);
            foreach (var code in codes)
            {
                int index = 0;
                void Add(int mi,int page,int usage,int input,int output=0,int feature=0)
                {
                    var name = code switch
                    {
                        green => "UGREEN Receiver", vgn => "Dragonfly F1 V2 Pro+",
                        compx => "2.4G Wireless Receiver", aula => "2.4G Wireless Device", _ => ""
                    };
                    string path = @"HID#VID_" + code.Replace(":","&PID_") + $"&MI_{mi:X2}&Col{++index:X2}#fixture";
                    var entry = (code,Parent(code),new HidPort(path,page,usage,input,output,feature,name));
                    (code is keyboard or hsMouse ? inventory.Ports : inventory.Shared).Add(entry);
                }
                switch (code)
                {
                    case hsMouse:
                        Add(1,0xffb5,1,8,8); Add(1,1,2,7);
                        break;
                    case green:
                        Add(0,1,6,9,2); Add(1,1,2,7); Add(1,0xffb5,1,8,8);
                        Add(2,1,6,16); Add(2,1,128,2); Add(2,12,1,3);
                        break;
                    case compx:
                        Add(0,1,6,9,2); Add(1,1,2,8); Add(1,0xff01,0,8); Add(1,0xff02,2,0,0,8);
                        Add(1,12,1,3); Add(1,1,128,2); for(int i=0;i<3;i++) Add(1,1,6,8);
                        break;
                    case aula:
                        Add(2,0xff01,1,65,65); Add(0,1,6,65,2); Add(1,1,128,2);
                        Add(1,12,1,3); Add(1,1,6,64); Add(1,0xff01,0xff01,4);
                        break;
                    case vgn:
                        Add(0,1,2,8); Add(1,0xff04,1,21,21); Add(1,0xff00,1,0,0,1032);
                        Add(1,0xff00,1,0,0,6); Add(1,0xff01,1,0,0,8); Add(1,0xff02,1,4);
                        Add(1,1,6,8,2); Add(1,1,128,2); Add(1,1,14,9); Add(1,1,6,21);
                        Add(1,12,1,3); Add(2,0xff60,97,64,64);
                        break;
                    case keyboard:
                        Add(0,1,6,9,2); Add(1,1,2,6); Add(2,1,6,16); Add(2,1,14,9);
                        Add(2,1,128,2); Add(2,12,1,3); Add(2,0xffff,1,4);
                        Add(3,0xff60,97,33,33); Add(4,0xff59,97,65,65);
                        break;
                }
            }
            return inventory;
        }
        var calls = new List<BatteryProtocol>();
        var trace = new List<string>();
        BatteryDevice[] Scan(DeviceReader.ReceiverInventory scan,int? standard=null,int? os=null,bool deferred=false,
            Func<string,int?>? osReading=null,Func<HidPort,string,Guid,DeviceReader.HidBattery?>? child=null)
        {
            calls.Clear(); trace.Clear();
            var ids = new Dictionary<string,Guid>();
            Guid Container(string parent) => ids.TryGetValue(parent,out var id) ? id : ids[parent]=Guid.NewGuid();
            Task<DeviceReader.PollResult> Poll(UsbTarget target)
            {
                calls.Add(target.Profile.Protocol);
                if (target.Profile.Protocol == BatteryProtocol.StandardHid)
                    return Task.FromResult(new DeviceReader.PollResult(standard.HasValue ?
                        [new(target.InputId!,"",target.Profile.Kind,standard)] : [],deferred,
                        deferred ? new(Issue:ProbeIssue.Cooldown) : standard.HasValue ?
                            new(ProbeReply.Matched,(ushort)target.Port.Input) : new(Issue:ProbeIssue.ReadFailed)));
                var probe = new ProbeObservation();
                var values = Session(target,q => target.Profile.Protocol switch
                {
                    BatteryProtocol.Hs6209 when q!.SequenceEqual(Packet(8,0xb5,1)) => [Packet(8,0xb5,1,1,88)],
                    BatteryProtocol.DragonflyStatus when q![1]==0xfd => [Packet(21,8,0xfd,0,1,2,3,4,5,6,0,1,0,14,0xd6)],
                    BatteryProtocol.DragonflyStatus when q![1]==2 => [Packet(21,8,2,0,0,4,0,1,69,0,0xab)],
                    BatteryProtocol.Sonix => [Packet(33,0xde,0xad,0xbe,0xef)],
                    _ => throw new Exception("Unexpected USB query")
                },observation:probe);
                if (!values.Any(d=>d.HasReading)) probe.Fail(ProbeIssue.NoValue);
                return Task.FromResult(new DeviceReader.PollResult(values,Evidence:probe.Evidence));
            }
            DeviceReader.ReadReceivers(scan,Poll,Container,(parent,_)=>Task.FromResult(
                osReading==null ? os : osReading(parent)),trace.Add,child==null ? null : port => {
                    string parent=scan.Ports.Concat(scan.Shared).Single(x=>x.Port==port).Parent;
                    return child(port,parent,Container(parent));
                }).GetAwaiter().GetResult();
            return WidgetState.From(scan.Devices.ToArray(),[]).Rows;
        }

        foreach (var code in new[]{aula,compx,keyboard,green})
        {
            var sample = Make(code);
            if (code==green)
            {
                var control=sample.Shared.Single(x=>x.Port.Page==0xffb5);
                sample.Shared.Remove(control);
                sample.Shared.Add((code,control.Parent,control.Port with {Product=""}));
            }
            int index = code==green ? 0 : 1;
            int level = code==compx ? 0 : 41;
            var rows=Scan(sample,child:(port,parent,id) => {
                if (port.Is(1,index==0 ? 6 : 2) || port.Page==0xff59) throw new Exception("wrong function");
                if (port.Page==1) return new(parent,id,255,null);
                return code==aula ? new(parent,id,level,null) : new(parent,id,null,level);
            });
            var report=FeedbackReport.Build(sample.Devices.ToArray(),trace.ToArray());
            check(rows[index].Percent==level && !rows[index].ShowReceiver && report.Contains("WindowsHid  ") &&
                !report.Contains("fixture") && (code==keyboard ? calls is [BatteryProtocol.Sonix] : calls.Count==0),
                code+" 的模拟 Windows 子设备或接口电量可独立补读，保留 0%，不查模拟键鼠和灯效页");
        }
        check(Scan(Make(aula),os:0,child:(_,_,_)=>throw new Exception("unnecessary"))[1].Percent==0 &&
            Scan(Make(green),child:(_,_,_)=>throw new Exception("unnecessary"))[0].Percent==88,
            "父设备真实零值和已验证厂商读数优先，不追加子设备属性查询");
        check(Scan(Make(compx),child:(_,p,id)=>new(p,id,62,63))[1].ShowReceiver &&
            trace.Any(l=>l.Contains("WindowsHid") && l.Contains("Ambiguous")) &&
            Scan(Make(aula),child:(_,p,id)=>new(p+"x",id,88,88))[1].ShowReceiver &&
            Scan(Make(aula),child:(_,p,_)=>new(p,Guid.NewGuid(),82,82))[1].ShowReceiver &&
            Scan(Make(aula),child:(_,p,id)=>new(p,id,101,255))[1].ShowReceiver,
            "子设备和接口电量冲突、父设备变化、容器不符或越界时不显示百分比");
        var silent = Make(aula);
        var namedKeyboard = new BatteryDevice(Row(green),"UGREEN Keyboard",DeviceKind.Keyboard,null,Connection.Usb);
        var composite = new DeviceReader.ReceiverInventory([namedKeyboard]);
        composite.Shared.AddRange(Make(green).Shared);
        check(Scan(composite)[1].Id==namedKeyboard.Id && calls.Count==0 &&
            !composite.Devices.Any(d=>d.Kind==DeviceKind.Mouse),
            "父设备已确认键盘时不能由泛称绿联接收器覆盖，也不执行鼠标备用查询");
        var different = Make(aula);
        for (int i=0; i<different.Shared.Count; i++)
        {
            var item = different.Shared[i];
            different.Shared[i] = (item.Code,item.Parent,item.Port with {Product="ATAS ZA641"});
        }
        check(Scan(different)[1] is {Name:"",Kind:DeviceKind.Keyboard,ShowReceiver:true,Percent:null} &&
            calls.Count==0 && !FeedbackReport.Build(different.Devices.ToArray(),trace.ToArray()).Contains("S98"),
            "与 S98 六集合相同的其他键盘不冒用型号或厂商协议");
        var generic = Make(compx);
        var status = new DeviceReader.BatteryCaps { Page=0xff02,Usage=2,Report=6,Bits=8,Count=7,Max=255,Absolute=1 };
        check(!status.Valid && Scan(generic)[1] is {Name:"",ShowReceiver:true,Percent:null} && calls.Count==0 &&
            generic.Shared.Single(t=>t.Port.Page==0xff02).Port.Feature==8,
            "九集合 FA70 的七字节状态数组不是标准电量，不索取第九字节或推断 RK98");
        silent.Devices.Add(new(Row(aula),"",DeviceKind.Keyboard,null,Connection.Usb));
        check(Scan(silent) is [_,{Kind:DeviceKind.Keyboard,ShowReceiver:true,Percent:null}] &&
            calls.Count==0 && silent.Devices.Count==2 && trace.Any(l=>l.Contains("WindowsBattery")),
            "完整扫描将无线键盘从 USB 行改为接收器，系统无值时不查询灯效接口或填充百分比");
        var unrelated = Make(aula,hsMouse);
        check(Scan(unrelated) is [{Kind:DeviceKind.Mouse,Percent:88},{Kind:DeviceKind.Keyboard,Percent:null,ShowReceiver:true}] &&
            calls is [BatteryProtocol.Hs6209],"无线键盘没有读数时，独立鼠标的有效电量不能填到键盘行");
        var combined = Make(aula,hsMouse);
        check(Scan(combined,os:0) is [{Percent:88},{Percent:0,ShowReceiver:false}] && calls is [BatteryProtocol.Hs6209],
            "无线键盘从本机系统属性取得零电量时保留独立鼠标读数，不访问键盘厂商端点");
        var zero = FeedbackReport.Build(combined.Devices.ToArray(),trace.ToArray());
        check(zero.Contains("WindowsBattery  Keyboard 0%") && zero.Contains("Mouse 88%  reply=Matched bytes=8 issue=None") &&
            !zero.Contains("fixture"),"空说明反馈可区分 Windows 的真实零值与独立鼠标的 8 字节模拟应答");
        var twins = Make(aula);
        string other = Parent(aula).Replace("fixture","second");
        foreach (var (code,_,port) in twins.Shared.ToArray())
            twins.Shared.Add((code,other,port with {Path=port.Path.Replace("fixture","second")}));
        var sameId = Scan(twins,osReading:parent=>parent==other ? 17 : 83);
        check(sameId[1].Id=="usb:"+other && sameId[1].Percent==17 && calls.Count==0 &&
            twins.Devices.Single(d=>d.Id==Row(aula)).Percent==83 &&
            !FeedbackReport.Build(twins.Devices.ToArray(),trace.ToArray()).Contains("second"),
            "同编号双接收器只取各自的模拟系统值，低电量优先且诊断不含实例路径");
        var byChild = Make(aula);
        byChild.Shared.AddRange(twins.Shared.Where(t=>t.Parent==other));
        var separate = Scan(byChild,child:(_,parent,id)=>new(parent,id,null,parent==other ? 21 : 79));
        check(separate[1].Percent==21 && separate[1].Id=="usb:"+other &&
            byChild.Devices.Single(d=>d.Id==Row(aula)).Percent==79 && calls.Count==0,
            "同一型号两套设备并存，子接口电量只回填各自的物理键盘");
        check(Scan(Make(aula),child:(port,p,id)=>new(p,id,port.Page==1?69:42,null))[1].ShowReceiver &&
            trace.Last().Contains("Ambiguous"),
            "同一接收器的不同接口读数不一致时不任选一个");
        var levels = Make(compx,green);
        levels.Devices.Add(new("xinput:1","",DeviceKind.Gamepad,null,Connection.Wired));
        levels.Devices.Add(new(Row(green),"",DeviceKind.Mouse,null,Connection.Usb));
        check(Scan(levels,os:54) is [{Kind:DeviceKind.Mouse,Percent:88},{Kind:DeviceKind.Keyboard,Percent:54},
            {Kind:DeviceKind.Gamepad,Connection:Connection.Wired,Percent:null}] &&
            calls is [BatteryProtocol.Hs6209] && levels.Devices.Count==4,
            "完整扫描合并系统键盘电量与绿联模拟回复，移除旧 USB 行，不向八字节键盘发送命令");
        foreach (var code in new[]{vgn,green})
        {
            DeviceReader.ReceiverInventory WithField()
            {
                var sample = code==green ? Make(green,compx) : Make(keyboard,vgn);
                var port = sample.Shared.Single(t=>t.Code==code && t.Port.Page==(code==green?0xffb5:0xff04));
                sample.Standard.Add((code,port.Parent,port.Port,DeviceReader.InputReport));
                return sample;
            }
            var ok = WithField();
            var control = ok.Standard.Single();
            var target = new UsbTarget(code,new(code==green?BatteryProtocol.Hs6209:BatteryProtocol.DragonflyStatus,""),
                control.Port,InputId:Row(code));
            var field = DeviceReader.StandardTarget(code,new(Row(code),"",DeviceKind.Mouse,null,Connection.Receiver),
                [(control.Port,DeviceReader.InputReport)])!;
            check(DeviceReader.CanPoll(field,0) && DeviceReader.CanPoll(target,1) && !DeviceReader.CanPoll(field,2),
                code+" 标准电量与专用协议共用接口时，两种查询分别限频");
            check(Scan(ok,0)[0].Percent==0 && calls.Contains(BatteryProtocol.StandardHid) &&
                !calls.Any(p=>p is BatteryProtocol.Hs6209 or BatteryProtocol.DragonflyStatus),
                code+" 系统 HID 返回真实 0% 时不再发送厂商查询");
            var busy = WithField();
            var held = Scan(busy,os:91,deferred:true);
            check(held[0].Percent==null && !calls.Any(p=>p is BatteryProtocol.Hs6209 or BatteryProtocol.DragonflyStatus) &&
                trace.Any(l=>l.Contains("StandardHid") && l.Contains("pending")),
                code+" 接口占用或限频时不叠加查询，不用备用属性冒充最新电量");
            var unnamed = WithField();
            for (int i=0;i<unnamed.Shared.Count;i++)
            {
                var item = unnamed.Shared[i];
                if (item.Code==code) unnamed.Shared[i]=(item.Code,item.Parent,item.Port with { Product="" });
            }
            check(Scan(unnamed)[0].Percent==null && !calls.Any(p=>p is BatteryProtocol.Hs6209 or BatteryProtocol.DragonflyStatus),
                code+" 标准读取失败且接收器身份不明时不追加厂商命令");
            var miss = WithField();
            var rows = Scan(miss);
            var feedback = FeedbackReport.Build(miss.Devices.ToArray(),trace.ToArray());
            check(feedback.Contains("StandardHid  无有效读数 / no valid reply  reply=None bytes=0 issue=ReadFailed") &&
                feedback.Contains(code==green ? "Mouse 88%  reply=Matched bytes=8" : "Mouse 69%  reply=Matched bytes=21") &&
                (code==green || feedback.Contains("Sonix  无有效读数 / no valid reply  reply=Rejected bytes=33 issue=NoValue")) &&
                !feedback.Contains("DEAD") && !feedback.Contains("fixture"),
                code+" 反馈保留主协议失败与备用读取结果，拒绝的键盘报文只保留长度和状态");
            check(rows[0].Id==Row(code) && rows[0].Percent==(code==green?88:69) && rows[1].ShowReceiver && rows[1].Percent==null &&
                trace.Any(l=>l.StartsWith(code+"  StandardHid") && l.Contains("no valid reply")) &&
                trace.Any(l=>l.StartsWith(code+"  ") && l.Contains("Mouse ")) &&
                miss.Devices.Count(d=>d.Kind==DeviceKind.Mouse)==1 &&
                calls.Count(p=>p is BatteryProtocol.Hs6209 or BatteryProtocol.DragonflyStatus)==1,
                code+" 声明了标准电量却读取失败时，仍查询已确认的接收器并只保留一行");
        }
    }
}
