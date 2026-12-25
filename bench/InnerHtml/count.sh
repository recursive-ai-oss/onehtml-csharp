#!/bin/sh
# Instructions per innerHTML write, by the difference of two run lengths: count.sh <InnerHtml.dll>. Linux, needs perf.
export DOTNET_TieredCompilation=0 DOTNET_ReadyToRun=0
run() { LC_ALL=C perf stat -x, -e instructions:u -o /dev/stdout dotnet "$@" 2>/dev/null | grep instructions | cut -d, -f1; }
for rows in 0 10 100 1000; do
  case $rows in 0) n=20000 ;; 10) n=4000 ;; 100) n=600 ;; *) n=100 ;; esac
  for watch in ${WATCH:-none hooks declared observer parse}; do
    a=$(run "$1" $rows $watch $n); b=$(run "$1" $rows $watch $((n * 2)))
    echo "rows=$rows $watch $(( (b - a) / n )) instructions, $(dotnet "$1" $rows $watch $n | sed 's/.*: \([0-9]* B\/write\).*/\1/')"
  done
done
