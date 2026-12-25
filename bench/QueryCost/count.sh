#!/bin/sh
# Instructions per operation, by the difference of two run lengths: count.sh <QueryCost.dll>. Linux, needs perf.
export DOTNET_TieredCompilation=0 DOTNET_ReadyToRun=0
run() { LC_ALL=C perf stat -x, -e instructions:u -o /dev/stdout dotnet "$@" 2>/dev/null | grep instructions | cut -d, -f1; }
for c in set-class set-attr insert-remove create parse; do
  n=1000000; [ $c = parse ] && n=40
  for s in "" searched; do
    a=$(run "$1" $c $n $s); b=$(run "$1" $c $((n * 2)) $s)
    echo "$c ${s:-cold} $(( (b - a) / n ))"
  done
done
