#!/bin/bash
cd "$(dirname "$0")/../../.." || exit 1
CJ=art_promo/ref/_raw/cookies.txt
UA='Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126 Safari/537.36'
fetch () {
  for i in 1 2 3; do
    code=$(curl -s -m 30 -b "$CJ" -c "$CJ" -A "$UA" -H 'Accept-Language: en-US,en;q=0.9' -o "$2" -w '%{http_code}' "$1")
    if [ "$code" = "200" ]; then echo "ok $code $2 $(wc -c < "$2")"; return 0; fi
    echo "retry $code $2"; sleep 6
  done
  echo "FAIL $1"
}
for sort in toprated trend mostrecent; do
  for p in 1 2 3; do
    fetch "https://steamcommunity.com/workshop/browse/?appid=1206560&browsesort=$sort&section=readytouseitems&numperpage=30&p=$p&l=english" "art_promo/ref/_raw/b_$sort$p.html"
  done
done
grep -ho 'filedetails/?id=[0-9]*' art_promo/ref/_raw/b_*.html | sed 's/.*id=//' | sort -u > art_promo/ref/_raw/ids.txt
echo "IDS: $(wc -l < art_promo/ref/_raw/ids.txt)"
args=""
n=0
while read -r id; do
  args="$args --data-urlencode publishedfileids[$n]=$id"
  n=$((n+1))
done < art_promo/ref/_raw/ids.txt
echo "QUERY: $n"
curl -s -m 45 -X POST 'https://api.steampowered.com/ISteamRemoteStorage/GetPublishedFileDetails/v1/' --data-urlencode "itemcount=$n" $args -o art_promo/ref/_raw/details.json
wc -c < art_promo/ref/_raw/details.json
node -v 2>/dev/null || echo "no node"
