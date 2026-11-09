#!/bin/zsh
# Plays one season of every country through the one-country check and writes the tally to
# docs/sweep/summary.txt. The country list must end with a newline, or `read` drops its last
# line and a country is silently never swept; a blank line is skipped rather than swept as a
# country with no code, which the check answers by doing nothing and passing.
cd "$(dirname "$0")/.."
out=docs/sweep/summary.txt
: > $out
while read -r code name; do
  [ -z "$code" ] && continue        # a blank line is not a country
  if FL26_COUNTRY=$code FL26_SEASONS=1 FL26_REPORT=/tmp/sweep-$code.txt \
     dotnet test FootballLifeModing.Tests --filter OneCountryTests --no-build 2>&1 | grep -q "^Пройден"; then
    echo "OK   $code $name" >> $out
  else
    echo "FAIL $code $name" >> $out
  fi
done < tools/countries.txt
echo "done: $(grep -c '^OK' $out) ok, $(grep -c '^FAIL' $out) failed, $(( $(grep -c '^OK' $out) + $(grep -c '^FAIL' $out) )) countries" >> $out
