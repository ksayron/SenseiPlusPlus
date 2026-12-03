"""Compile/run displayed C# examples on .NET 10 with invariant formatting.

EF examples inspect tracking/query translation using the existing provider;
they do not open a database connection or HTTP listener.
"""
from pathlib import Path
from concurrent.futures import ThreadPoolExecutor
import json
import re
import subprocess

root = Path(__file__).resolve().parents[1]
examples = json.loads((root/'backend/src/Modules/Learning/Sensei.Modules.Learning.Application/Content/Reading/examples.json').read_text(encoding='utf-8'))
version = re.search(r'Include="Npgsql.EntityFrameworkCore.PostgreSQL" Version="([^"]+)"', (root/'backend/Directory.Packages.props').read_text(encoding='utf-8')).group(1)
folder = root/'.tmp/learning-refresh/verified-examples'
folder.mkdir(parents=True, exist_ok=True)
def check(item):
    directory = folder/item['key']; directory.mkdir(exist_ok=True)
    dependency = f'<PackageReference Include="Npgsql.EntityFrameworkCore.PostgreSQL" Version="{version}"/>' if 'Microsoft.EntityFrameworkCore' in item['code'] else ''
    (directory/'Example.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup><ItemGroup><FrameworkReference Include="Microsoft.AspNetCore.App"/>'+dependency+'</ItemGroup></Project>',encoding='utf-8')
    lines=item['code'].splitlines(); index=0
    while index<len(lines) and lines[index].startswith('using ') and lines[index].endswith(';'): index+=1
    lines.insert(index,'System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;')
    (directory/'Program.cs').write_text('\n'.join(lines),encoding='utf-8')
    process=subprocess.run(['dotnet','run','--project',str(directory/'Example.csproj'),'-v','quiet'],capture_output=True,text=True,encoding='utf-8',errors='replace',timeout=180)
    output=process.stdout.strip()
    return dict(key=item['key'],ok=process.returncode==0 and (item['expected'] is None or output==item['expected']),output=output,errors=process.stderr,expected=item['expected'])
with ThreadPoolExecutor(max_workers=3) as pool: results=list(pool.map(check,examples))
(root/'.tmp/learning-refresh/example-results.json').write_text(json.dumps(results,indent=2),encoding='utf-8')
print(f"C# examples: {sum(item['ok'] for item in results)}/{len(results)} passed")
for item in results:
    if not item['ok']: print(json.dumps(item,ensure_ascii=True))
raise SystemExit(0 if all(item['ok'] for item in results) else 1)
