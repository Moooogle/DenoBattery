"""Re-run the same USB ID gate comparison. Does not measure hardware success."""
import csv
import subprocess
from pathlib import Path

root = Path(__file__).resolve().parents[1]
folder = root / 'release' / 'Compatibility'
checks = root / 'tools/WidgetChecks/bin/Release/net10.0/WidgetChecks.dll'
codes = set(subprocess.check_output(['dotnet', str(checks), '--usb-ids'], text=True).splitlines())
with (folder / 'Deno-USB-check.csv').open(encoding='utf-8-sig', newline='') as f:
    rows = list(csv.reader(f))[1:]
sample = {row[2] for row in rows if row[0] == '上游硬件实测列表'}
assert len(sample) == 53
with (folder / 'Deno-MultiDevice-check.csv').open('w', encoding='utf-8-sig', newline='') as f:
    writer = csv.writer(f)
    writer.writerow(['样本来源','产品或连接方式','VID:PID','旧版入口','新版入口','新版实机测试','公开资料'])
    for source, model, code, before, _, _, link in rows:
        writer.writerow([source, model, code, before, '进入 HID 接口检查' if code in codes else '跳过', '未进行', link])
print(f'{len(codes)} USB IDs, {len(sample & codes)} of {len(sample)} distinct sample IDs pass the ID gate.')
