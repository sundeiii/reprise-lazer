// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Users;

namespace osu.Game.Skinning.Select
{
    /// <summary>
    /// Reprise: the time where a player is, for stable's user panels ("20:50 @ Estonia"). Stable had it from the game itself (its UTC offset at
    /// login); a lazer player's isn't known, so it's their country's (its main zone: in a country with several, as in the United States, the
    /// first of tz's zone.tab, mostly its capital's).
    /// </summary>
    public static class CountryTimeZones
    {
        private const string zones =
            "AD:Europe/Andorra,AE:Asia/Dubai,AF:Asia/Kabul,AG:America/Antigua,AI:America/Anguilla,AL:Europe/Tirane,AM:Asia/Yerevan,AO:Africa/Luanda,"
            + "AR:America/Argentina/Buenos_Aires,AS:Pacific/Pago_Pago,AT:Europe/Vienna,AU:Australia/Sydney,AW:America/Aruba,AX:Europe/Mariehamn,"
            + "AZ:Asia/Baku,BA:Europe/Sarajevo,BB:America/Barbados,BD:Asia/Dhaka,BE:Europe/Brussels,BF:Africa/Ouagadougou,BG:Europe/Sofia,"
            + "BH:Asia/Bahrain,BI:Africa/Bujumbura,BJ:Africa/Porto-Novo,BM:Atlantic/Bermuda,BN:Asia/Brunei,BO:America/La_Paz,BR:America/Sao_Paulo,"
            + "BS:America/Nassau,BT:Asia/Thimphu,BW:Africa/Gaborone,BY:Europe/Minsk,BZ:America/Belize,CA:America/Toronto,CD:Africa/Kinshasa,"
            + "CF:Africa/Bangui,CG:Africa/Brazzaville,CH:Europe/Zurich,CI:Africa/Abidjan,CL:America/Santiago,CM:Africa/Douala,CN:Asia/Shanghai,"
            + "CO:America/Bogota,CR:America/Costa_Rica,CU:America/Havana,CV:Atlantic/Cape_Verde,CW:America/Curacao,CY:Asia/Nicosia,CZ:Europe/Prague,"
            + "DE:Europe/Berlin,DJ:Africa/Djibouti,DK:Europe/Copenhagen,DM:America/Dominica,DO:America/Santo_Domingo,DZ:Africa/Algiers,"
            + "EC:America/Guayaquil,EE:Europe/Tallinn,EG:Africa/Cairo,ER:Africa/Asmara,ES:Europe/Madrid,ET:Africa/Addis_Ababa,FI:Europe/Helsinki,"
            + "FJ:Pacific/Fiji,FO:Atlantic/Faroe,FR:Europe/Paris,GA:Africa/Libreville,GB:Europe/London,GD:America/Grenada,GE:Asia/Tbilisi,"
            + "GF:America/Cayenne,GG:Europe/Guernsey,GH:Africa/Accra,GI:Europe/Gibraltar,GL:America/Nuuk,GM:Africa/Banjul,GN:Africa/Conakry,"
            + "GP:America/Guadeloupe,GQ:Africa/Malabo,GR:Europe/Athens,GT:America/Guatemala,GU:Pacific/Guam,GW:Africa/Bissau,GY:America/Guyana,"
            + "HK:Asia/Hong_Kong,HN:America/Tegucigalpa,HR:Europe/Zagreb,HT:America/Port-au-Prince,HU:Europe/Budapest,ID:Asia/Jakarta,"
            + "IE:Europe/Dublin,IL:Asia/Jerusalem,IM:Europe/Isle_of_Man,IN:Asia/Kolkata,IQ:Asia/Baghdad,IR:Asia/Tehran,IS:Atlantic/Reykjavik,"
            + "IT:Europe/Rome,JE:Europe/Jersey,JM:America/Jamaica,JO:Asia/Amman,JP:Asia/Tokyo,KE:Africa/Nairobi,KG:Asia/Bishkek,KH:Asia/Phnom_Penh,"
            + "KN:America/St_Kitts,KP:Asia/Pyongyang,KR:Asia/Seoul,KW:Asia/Kuwait,KY:America/Cayman,KZ:Asia/Almaty,LA:Asia/Vientiane,"
            + "LB:Asia/Beirut,LC:America/St_Lucia,LI:Europe/Vaduz,LK:Asia/Colombo,LR:Africa/Monrovia,LS:Africa/Maseru,LT:Europe/Vilnius,"
            + "LU:Europe/Luxembourg,LV:Europe/Riga,LY:Africa/Tripoli,MA:Africa/Casablanca,MC:Europe/Monaco,MD:Europe/Chisinau,ME:Europe/Podgorica,"
            + "MG:Indian/Antananarivo,MK:Europe/Skopje,ML:Africa/Bamako,MM:Asia/Yangon,MN:Asia/Ulaanbaatar,MO:Asia/Macau,MQ:America/Martinique,"
            + "MR:Africa/Nouakchott,MT:Europe/Malta,MU:Indian/Mauritius,MV:Indian/Maldives,MW:Africa/Blantyre,MX:America/Mexico_City,"
            + "MY:Asia/Kuala_Lumpur,MZ:Africa/Maputo,NA:Africa/Windhoek,NC:Pacific/Noumea,NE:Africa/Niamey,NG:Africa/Lagos,NI:America/Managua,"
            + "NL:Europe/Amsterdam,NO:Europe/Oslo,NP:Asia/Kathmandu,NZ:Pacific/Auckland,OM:Asia/Muscat,PA:America/Panama,PE:America/Lima,"
            + "PF:Pacific/Tahiti,PG:Pacific/Port_Moresby,PH:Asia/Manila,PK:Asia/Karachi,PL:Europe/Warsaw,PR:America/Puerto_Rico,PS:Asia/Gaza,"
            + "PT:Europe/Lisbon,PY:America/Asuncion,QA:Asia/Qatar,RE:Indian/Reunion,RO:Europe/Bucharest,RS:Europe/Belgrade,RU:Europe/Moscow,"
            + "RW:Africa/Kigali,SA:Asia/Riyadh,SC:Indian/Mahe,SD:Africa/Khartoum,SE:Europe/Stockholm,SG:Asia/Singapore,SI:Europe/Ljubljana,"
            + "SK:Europe/Bratislava,SL:Africa/Freetown,SM:Europe/San_Marino,SN:Africa/Dakar,SO:Africa/Mogadishu,SR:America/Paramaribo,"
            + "SS:Africa/Juba,SV:America/El_Salvador,SY:Asia/Damascus,SZ:Africa/Mbabane,TD:Africa/Ndjamena,TG:Africa/Lome,TH:Asia/Bangkok,"
            + "TJ:Asia/Dushanbe,TL:Asia/Dili,TM:Asia/Ashgabat,TN:Africa/Tunis,TO:Pacific/Tongatapu,TR:Europe/Istanbul,TT:America/Port_of_Spain,"
            + "TW:Asia/Taipei,TZ:Africa/Dar_es_Salaam,UA:Europe/Kyiv,UG:Africa/Kampala,US:America/New_York,UY:America/Montevideo,"
            + "UZ:Asia/Tashkent,VA:Europe/Vatican,VC:America/St_Vincent,VE:America/Caracas,VG:America/Tortola,VI:America/St_Thomas,"
            + "VN:Asia/Ho_Chi_Minh,VU:Pacific/Efate,WS:Pacific/Apia,XK:Europe/Belgrade,YE:Asia/Aden,YT:Indian/Mayotte,ZA:Africa/Johannesburg,"
            + "ZM:Africa/Lusaka,ZW:Africa/Harare";

        private static readonly Dictionary<string, string> zone_ids = zones.Split(',').Select(z => z.Split(':')).ToDictionary(z => z[0], z => z[1]);

        private static readonly Dictionary<CountryCode, TimeZoneInfo?> found = new Dictionary<CountryCode, TimeZoneInfo?>();

        /// <summary>The time now in the country, or null when its zone isn't known (or the system hasn't got it).</summary>
        public static DateTimeOffset? Now(CountryCode country)
        {
            TimeZoneInfo? zone;

            lock (found)
            {
                if (!found.TryGetValue(country, out zone))
                {
                    zone = null;

                    if (zone_ids.TryGetValue(country.ToString(), out string? id))
                    {
                        try
                        {
                            zone = TimeZoneInfo.FindSystemTimeZoneById(id);
                        }
                        catch (Exception)
                        {
                            // Not on this system (an older one without its IANA names).
                        }
                    }

                    found[country] = zone;
                }
            }

            return zone == null ? null : TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone);
        }
    }
}
