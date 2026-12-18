# Run with PowerShell 7. Structured school data from Wikidata (CC0).
# Ward names and codes adapted from Open Admin Data (CC BY 4.0)
# https://github.com/open-admin-data/vietnam-administrative-divisions
# https://creativecommons.org/licenses/by/4.0/
$ErrorActionPreference='Stop'
$dir=Join-Path $PSScriptRoot '../backend/src/TPAI.Module.ExamReadiness/Academic/DirectoryData'
$repo='open-admin-data/vietnam-administrative-divisions'
$sha=(Invoke-RestMethod "https://api.github.com/repos/$repo/commits/main").sha
$wards=Invoke-RestMethod "https://raw.githubusercontent.com/$repo/$sha/data/all-ward.json"
if(($wards.id | Sort-Object -Unique).Count -ne 3321 -or ($wards.parent.id | Sort-Object -Unique).Count -ne 34){throw 'Review changed administrative reference'}
$query=@"
SELECT DISTINCT ?s ?name ?address ?area ?updated WHERE {
 ?s wdt:P17 wd:Q881; wdt:P31 wd:Q9826; rdfs:label ?name; schema:dateModified ?updated .
 FILTER(lang(?name)="vi")
 OPTIONAL { ?s wdt:P6375 ?address }
 OPTIONAL { ?s wdt:P131 ?loc . ?loc rdfs:label ?area FILTER(lang(?area)="vi") }
} ORDER BY ?s LIMIT 1000
"@
$rows=(Invoke-RestMethod ('https://query.wikidata.org/sparql?format=json&query='+[uri]::EscapeDataString($query)) -TimeoutSec 60).results.bindings
$schools=foreach($group in ($rows | Group-Object {$_.s.value})){
 $r=$group.Group[0]
 if($r.name.value -notmatch 'Trung học phổ thông|THPT'){continue}
 $province=@($wards.parent | Where-Object {$_.name.local -eq $r.area.value} | Select-Object -ExpandProperty id -Unique)
 [ordered]@{id=$r.s.value.Split('/')[-1];name=$r.name.value;address=$r.address.value;area=$r.area.value;province=if($province.Count -eq 1 -and $group.Count -eq 1){$province[0]}else{''};updated=$r.updated.value;level='THPT';url=$r.s.value.Replace('http:','https:');status='UNVERIFIED'}
}
if(!$schools){throw 'No schools'}
$admin=foreach($w in $wards){@($w.parent.id,$w.parent.name.local,$w.id,$w.name.local) -join '|'}
$admin | Set-Content "$dir/wards.txt" -Encoding utf8
ConvertTo-Json -InputObject @($schools) -Compress | Set-Content "$dir/schools.json" -Encoding utf8
"Open Admin Data (CC BY 4.0) https://github.com/$repo/tree/$sha • names and codes only • 19/2025/QĐ-TTg • https://creativecommons.org/licenses/by/4.0/","Wikidata CC0 • P17=Q881 P31=Q9826 • $($schools.Count) THPT • $([datetime]::UtcNow.ToString('yyyy-MM-dd'))" | Set-Content "$dir/SOURCES.md"
