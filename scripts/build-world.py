"""Rebuild the offline atlas with Shapely 2 and Natural Earth's public domain country data.
Usage: python3 scripts/build-world.py ne_110m_admin_0_countries.geojson
https://github.com/nvkelso/natural-earth-vector/tree/master/geojson
The game groups modern outlines by scenario theater, not historical legal boundaries.
"""
import json
import sys
from pathlib import Path
from shapely.geometry import shape, box
from shapely import union_all, get_parts, set_precision

path = Path('content/scenarios/world_1936.json')
atlas = json.loads(path.read_text())
features = json.loads(Path(sys.argv[1]).read_text())['features']
countries = {f['properties']['ADM0_A3']: shape(f['geometry']).buffer(0) for f in features}

def take(ids):
    return union_all([countries.pop(k) for k in ids.split()])

zones = {key: take(ids) for key, ids in {
    'JPN_HOME':'JPN', 'JPN_KOR':'PRK KOR', 'GBR_HOME':'GBR',
    'GER_HOME':'DEU', 'ITA_HOME':'ITA', 'POL_HOME':'POL CZE SVK HUN ROU',
    'ESP_HOME':'ESP PRT', 'SCA_HOME':'SWE NOR FIN DNK', 'TUR_HOME':'TUR',
    'PER_GULF':'IRN IRQ KWT', 'IND_RAJ':'IND PAK BGD MMR LKA',
    'SEA_IND':'LAO KHM VNM', 'DEI_OIL':'IDN TLS', 'AUS_DOM':'AUS',
    'AFR_NORTH':'MAR EGY LBY DZA TUN SAH MRT MLI NER TCD SDN',
    'CAN_DOM':'CAN', 'MEX_HOME':'MEX BLZ HND GTM NIC CRI PAN SLV',
    'BRA_HOME':'BRA PER BOL COL VEN ECU GUY SUR', 'ARG_HOME':'ARG CHL PRY URY'
}.items()}
zones['AFR_SOUTH'] = take(' '.join(f['properties']['ADM0_A3'] for f in features
    if f['properties']['CONTINENT']=='Africa' and f['properties']['ADM0_A3'] in countries))
france = take('FRA')
zones['FRA_HOME'] = france.intersection(box(-10,40,12,55))
zones['BRA_HOME'] |= france - zones['FRA_HOME']
usa = take('USA')
zones['USA_EAST'] = usa & box(-98,20,-60,51)
zones['USA_WEST'] = usa - zones['USA_EAST']
sov = take('RUS KAZ UKR BLR UZB TJK KGZ TKM ARM AZE GEO MDA')
zones['SOV_WEST'] = sov & box(18,20,59,90)
zones['SOV_SIB'] = sov & box(59,20,115,90)
zones['SOV_FE'] = sov - box(18,20,115,90)
china = take('CHN TWN')
zones['CHN_WEST'] = china & box(60,18,103,60)
zones['CHN_EAST'] = china & box(114,26,124,35)
zones['CHN_NORTH'] = (china & box(103,34,140,60)) - zones['CHN_EAST']
zones['CHN_SOUTH'] = china - union_all([zones[k] for k in ('CHN_WEST','CHN_EAST','CHN_NORTH')])

def project(x,y):
    return [round((x+180)/360,7),round((90-y)/180,7)]

def rings(geom):
    for p in sorted(get_parts(set_precision(geom, .001)), key=lambda p:-p.area):
        if p.area < .002:
            continue
        assert not p.interiors
        yield [project(x,y) for x,y in list(p.exterior.coords)[:-1]]

for r in atlas['regions']:
    geom = zones[r['id']]
    # Strategic neighbors include sea routes. Only a shared boundary allows overland supply.
    r['landNeighbors'] = [key for key in r['neighbors']
                          if geom.boundary.intersection(zones[key].boundary).length > .001]
    main = max(get_parts(geom),key=lambda p:p.area)
    center = main.centroid if main.contains(main.centroid) else main.representative_point()
    r['centerX'],r['centerY'] = project(center.x,center.y)
    r['polygon'], *r['islands'] = rings(geom)
capitals = dict(CHN=(121.47,31.23),JPN=(139.7,35.7),SOV=(37.6,55.75),GBR=(-.12,51.5),
    FRA=(2.35,48.86),GER=(13.4,52.5),ITA=(12.5,41.9),POL=(21,52.2),ESP=(-3.7,40.4),
    TUR=(32.85,39.93),SCA=(18,59.3),IRN=(51.4,35.7),HOL=(106.8,-6.3),AUS=(149.1,-35.3),
    USA=(-77,38.9),CAN=(-75.7,45.4),MEX=(-99.1,19.4),BRA=(-43.2,-22.9),ARG=(-58.38,-34.6))
for n in atlas['nations']:
    n['capitalX'],n['capitalY'] = project(*capitals[n['code']])
atlas['background'] = list(rings(union_all(list(countries.values()))))
atlas['version'] = '1.2.0'
# Keep points on one line per ring.
import re
s = json.dumps(atlas, ensure_ascii=False, indent=2)
s = re.sub(r'\[\s*(0?\.\d+|[01]\.0),\s*([01]\.\d+)\s*\]',r'[\1,\2]',s)
s = re.sub(r'\],\s*\[(?=\d)','],[',s)
path.write_text(s+'\n')
