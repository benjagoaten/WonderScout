// Nation names in the app's 10 languages -> src/FM27YouthRadar.App/i18n/nations.json
// Run: node tools/i18n/nations.js   (names: Unicode CLDR via Intl.DisplayNames; football-specific ones below)
// nations.tsv: FM nation uid, FIFA code, name and short name from a Danish FM27 (CLI: FM27YouthRadar nations)
const fs = require('fs'), path = require('path');
const LANGS = ['en', 'da', 'es', 'pt', 'de', 'fr', 'it', 'tr', 'zh', 'ru'];
const ISO = Object.fromEntries((
  'ALG:DZ ANG:AO BEN:BJ BOT:BW BFA:BF BDI:BI CMR:CM CPV:CV CTA:CF CHA:TD DJI:DJ EGY:EG EQG:GQ ETH:ET GAB:GA GAM:GM GHA:GH GUI:GN GNB:GW ' +
  'CIV:CI KEN:KE LES:LS LBR:LR LBY:LY MAD:MG MWI:MW MLI:ML MTN:MR MRI:MU MAR:MA MOZ:MZ NAM:NA NIG:NE NGA:NG RWA:RW STP:ST SEN:SN SEY:SC ' +
  'SLE:SL SOM:SO RSA:ZA SDN:SD SWZ:SZ TAN:TZ CGO:CG TOG:TG TUN:TN UGA:UG COD:CD ZAM:ZM ZIM:ZW AFG:AF BHR:BH BAN:BD BRU:BN CHN:CN HKG:HK ' +
  'IND:IN IDN:ID IRN:IR IRQ:IQ JPN:JP JOR:JO CAM:KH KAZ:KZ KUW:KW KGZ:KG LAO:LA LBN:LB MAC:MO MAS:MY MDV:MV MYA:MM NEP:NP PRK:KP OMA:OM ' +
  'PAK:PK QAT:QA KSA:SA SGP:SG KOR:KR SRI:LK SYR:SY TPE:TW TJK:TJ THA:TH PHI:PH TKM:TM UAE:AE UZB:UZ VIE:VN YEM:YE ATG:AG ARU:AW BRB:BB ' +
  'BLZ:BZ BER:BM CAN:CA CAY:KY CRC:CR CUB:CU DMA:DM SLV:SV GRN:GD GUA:GT GUY:GY HAI:HT HON:HN JAM:JM MEX:MX CUW:CW NCA:NI PAN:PA PUR:PR ' +
  'LCA:LC SKN:KN VIN:VC SUR:SR BAH:BS TRI:TT USA:US ALB:AL AND:AD ARM:AM AUT:AT AZE:AZ BEL:BE BLR:BY BIH:BA BUL:BG CRO:HR CYP:CY CZE:CZ ' +
  'DEN:DK EST:EE FRO:FO FIN:FI FRA:FR GEO:GE GER:DE GRE:GR HUN:HU ISL:IS ISR:IL ITA:IT LVA:LV LIE:LI LTU:LT LUX:LU MKD:MK MLT:MT MDA:MD ' +
  'NED:NL NOR:NO POL:PL POR:PT IRL:IE ROU:RO RUS:RU SMR:SM SVK:SK SVN:SI ESP:ES SWE:SE SUI:CH TUR:TR UKR:UA SRB:RS AUS:AU FIJ:FJ NZL:NZ ' +
  'PNG:PG SOL:SB VAN:VU SAM:WS ARG:AR BOL:BO BRA:BR CHI:CL COL:CO ECU:EC PAR:PY PER:PE URU:UY VEN:VE PLE:PS ASA:AS MNG:MN GUM:GU ERI:ER ' +
  'AIA:AI VGB:VG MSR:MS VIR:VI TCA:TC NCL:NC BHU:BT DOM:DO GIB:GI KOS:XK GUF:GF GLP:GP MTQ:MQ SMA:SX SMN:MF REU:RE MAY:YT COM:KM TLS:TL ' +
  'SSD:SS FSM:FM MNE:ME BLM:BL').split(' ').map(x => x.split(':')));
// not countries in CLDR, or football uses another name:      en, da, es, pt, de, fr, it, tr, zh, ru
const OWN = {
  ENG: ['England', 'England', 'Inglaterra', 'Inglaterra', 'England', 'Angleterre', 'Inghilterra', 'İngiltere', '英格兰', 'Англия'],
  SCO: ['Scotland', 'Skotland', 'Escocia', 'Escócia', 'Schottland', 'Écosse', 'Scozia', 'İskoçya', '苏格兰', 'Шотландия'],
  WAL: ['Wales', 'Wales', 'Gales', 'País de Gales', 'Wales', 'Pays de Galles', 'Galles', 'Galler', '威尔士', 'Уэльс'],
  NIR: ['Northern Ireland', 'Nordirland', 'Irlanda del Norte', 'Irlanda do Norte', 'Nordirland', 'Irlande du Nord', 'Irlanda del Nord', 'Kuzey İrlanda', '北爱尔兰', 'Северная Ирландия'],
  TAH: ['Tahiti', 'Tahiti', 'Tahití', 'Taiti', 'Tahiti', 'Tahiti', 'Tahiti', 'Tahiti', '塔希提', 'Таити'],
  ZAN: ['Zanzibar', 'Zanzibar', 'Zanzíbar', 'Zanzibar', 'Sansibar', 'Zanzibar', 'Zanzibar', 'Zanzibar', '桑给巴尔', 'Занзибар'],
  BOE: ['Bonaire', 'Bonaire', 'Bonaire', 'Bonaire', 'Bonaire', 'Bonaire', 'Bonaire', 'Bonaire', '博奈尔', 'Бонайре'],
  TPE: ['Chinese Taipei', 'Kinesisk Taipei', 'China Taipéi', 'Taipé Chinesa', 'Chinesisch Taipeh', 'Taipei chinois', 'Taipei Cinese', 'Çin Taipeyi', '中华台北', 'Китайский Тайбэй'],
  COD: ['DR Congo', 'DR Congo', 'RD Congo', 'RD Congo', 'DR Kongo', 'RD Congo', 'RD Congo', 'Kongo DC', '刚果（金）', 'ДР Конго'],
  CGO: ['Congo', 'Congo', 'Congo', 'Congo', 'Kongo', 'Congo', 'Congo', 'Kongo', '刚果（布）', 'Конго'],
  USA: ['USA', 'USA', 'Estados Unidos', 'Estados Unidos', 'USA', 'États-Unis', 'Stati Uniti', 'ABD', '美国', 'США'],
  CIV: ['Ivory Coast', 'Elfenbenskysten', 'Costa de Marfil', 'Costa do Marfim', 'Elfenbeinküste', "Côte d'Ivoire", "Costa d'Avorio", 'Fildişi Sahili', '科特迪瓦', 'Кот-д’Ивуар'],
  MYA: ['Myanmar', 'Myanmar', 'Myanmar', 'Mianmar', 'Myanmar', 'Myanmar', 'Myanmar', 'Myanmar', '缅甸', 'Мьянма'],
  SMA: ['Sint Maarten', 'Sint Maarten', 'Sint Maarten', 'Sint Maarten', 'Sint Maarten', 'Sint Maarten', 'Sint Maarten', 'Sint Maarten', '荷属圣马丁', 'Синт-Мартен'],
};
const names = Object.fromEntries(LANGS.map(l => [l, new Intl.DisplayNames([l === 'pt' ? 'pt-BR' : l === 'zh' ? 'zh-Hans' : l], { type: 'region', style: 'short', fallback: 'none' })]));
const out = {}, missing = [];
for (const line of fs.readFileSync(path.join(__dirname, 'nations.tsv'), 'utf8').split(/\r?\n/).filter(Boolean)) {
  const [uid, code, , daShort] = line.split('\t');
  let row = OWN[code];
  if (!row) {
    if (!ISO[code]) { missing.push(code); continue; }
    row = LANGS.map(l => names[l].of(ISO[code]));
    if (row.some(x => !x)) { missing.push(code + ' (no name)'); continue; }
    row[1] = daShort.replace(/ \(.*\)$/, '');   // Danish: exactly what the Danish game writes ("Holland", "Tjekkiet")
  }
  out[uid] = row;
}
if (missing.length) { console.error('MISSING: ' + missing.join(', ')); process.exit(1); }
const target = path.join(__dirname, '..', '..', 'src', 'FM27YouthRadar.App', 'i18n', 'nations.json');
fs.writeFileSync(target, '{\n "languages": ' + JSON.stringify(LANGS) + ',\n "nations": {\n' +
  Object.entries(out).map(([k, v]) => '  "' + k + '": ' + JSON.stringify(v)).join(',\n') + '\n }\n}\n');
console.log(Object.keys(out).length + ' nations');
