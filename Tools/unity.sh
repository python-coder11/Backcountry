#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
version=$(awk '/^m_EditorVersion:/ {print $2}' ProjectSettings/ProjectVersion.txt)
unity=${UNITY:-"/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity"}
mkdir -p Logs TestResults Builds Captures

editor() {
    local log="$PWD/Logs/$1.log"
    shift
    "$unity" -batchmode -projectPath "$PWD" -logFile "$log" "$@" || {
        tail -80 "$log" >&2
        return 1
    }
}

test_skiing() {
    editor test -nographics -runTests -testPlatform EditMode -testResults "$PWD/TestResults/edit.xml"
    head -2 TestResults/edit.xml
    grep -q '<test-run .*result="Passed" .*passed="[1-9]' TestResults/edit.xml
}

test_play() {
    editor play -runTests -testPlatform PlayMode -testResults "$PWD/TestResults/play.xml"
    head -2 TestResults/play.xml
    grep -q '<test-run .*result="Passed" .*passed="[1-9]' TestResults/play.xml
}

build_mac() {
    # Guard against iCloud Drive duplicate/evicted cache files causing TypeDB or Burst hash errors
    rm -rf Library/BuildPlayerData Library/BurstCache
    editor build -quit -executeMethod Backcountry.Editor.MacBuild.Run
    local app=Builds/Backcountry.app
    file "$app/Contents/MacOS/Backcountry"
    codesign --verify --deep --verbose "$app"
}

capture_run() {
    local player=Builds/Backcountry.app/Contents/MacOS/Backcountry
    touch Captures/.started
    "$player" -screen-fullscreen 0 -screen-width 1280 -screen-height 720 \
        -logFile "$PWD/Logs/capture.log" -backcountryCapture "$PWD/Captures" > Logs/player-startup.log
    grep -E '^Capture [0-9]|^SMOKE' Logs/capture.log
    grep -q '^SMOKE PASSED' Logs/capture.log
}

profile_run() {
    Builds/Backcountry.app/Contents/MacOS/Backcountry -screen-fullscreen 0 -screen-width 1280 -screen-height 720 \
        -logFile "$PWD/Logs/profile.log" -backcountryCapture "$PWD/Captures" -backcountryProfile > Logs/profile-startup.log
    grep '^PROFILE' Logs/profile.log
    grep -q '^PROFILE COMPLETE' Logs/profile.log
}

scenic_run() {
    local w="${2:-3840}"
    local h="${3:-2160}"
    Builds/Backcountry.app/Contents/MacOS/Backcountry -screen-fullscreen 0 -screen-width "$w" -screen-height "$h" \
        -logFile "$PWD/Logs/scenic.log" -backcountryCapture "$PWD/Captures" -backcountryScenic > Logs/scenic-startup.log
    grep -E '^Capture |^SCENIC' Logs/scenic.log
    grep -q '^SCENIC PASSED' Logs/scenic.log
}

pov_run() {
    local out="${2:-$PWD/Captures/FirstPerson}"
    local w="${3:-3840}"
    local h="${4:-2160}"
    mkdir -p "$out"
    Builds/Backcountry.app/Contents/MacOS/Backcountry -screen-fullscreen 0 -screen-width "$w" -screen-height "$h" \
        -logFile "$PWD/Logs/pov.log" -backcountryCapture "$out" -firstPersonFilm > Logs/pov-startup.log
    grep -q '^POV 1080 ' Logs/pov.log
    ffmpeg -loglevel error -y -framerate 30 -start_number 1 -i "$out/pov-%04d.png" \
        -f f32le -ar 48000 -ac 2 -i "$out/mix.f32" -t 36 -c:v libx264 -preset fast -crf 17 \
        -pix_fmt yuv420p -c:a aac -b:a 192k -movflags +faststart "$out.mp4"
}

envqa_run() {
    local w="${2:-3840}"
    local h="${3:-2160}"
    mkdir -p Captures/EnvQA
    Builds/Backcountry.app/Contents/MacOS/Backcountry -screen-fullscreen 0 -screen-width "$w" -screen-height "$h" \
        -logFile "$PWD/Logs/envqa.log" -backcountryCapture "$PWD/Captures/EnvQA" -backcountryEnvQA > Logs/envqa-startup.log
    grep -E '^Capture |^ENVQA' Logs/envqa.log
    grep -q '^ENVQA PASSED' Logs/envqa.log
}

rockqa_run() {
    local out="${2:-$PWD/Captures/Rocks4K}"
    local w="${3:-3840}"
    local h="${4:-2160}"
    mkdir -p "$out"
    Builds/Backcountry.app/Contents/MacOS/Backcountry -screen-fullscreen 0 -screen-width "$w" -screen-height "$h" \
        -logFile "$PWD/Logs/rockqa.log" -backcountryCapture "$out" -backcountryRockQA > Logs/rockqa-startup.log
    grep -E '^Capture |^ROCKQA' Logs/rockqa.log
    grep -q '^ROCKQA PASSED' Logs/rockqa.log
}

mechqa_run() {
    local out="${2:-$PWD/Captures/Mech4K}"
    local w="${3:-3840}"
    local h="${4:-2160}"
    mkdir -p "$out"
    Builds/Backcountry.app/Contents/MacOS/Backcountry -screen-fullscreen 0 -screen-width "$w" -screen-height "$h" \
        -logFile "$PWD/Logs/mechqa.log" -backcountryCapture "$out" -backcountryMechQA > Logs/mechqa-startup.log
    grep -E '^Capture |^MECHQA' Logs/mechqa.log
    grep -q '^MECHQA PASSED' Logs/mechqa.log
}

parkqa_run() {
    local out="${2:-$PWD/Captures/Park4K}"
    local w="${3:-3840}"
    local h="${4:-2160}"
    mkdir -p "$out"
    Builds/Backcountry.app/Contents/MacOS/Backcountry -screen-fullscreen 0 -screen-width "$w" -screen-height "$h" \
        -logFile "$PWD/Logs/parkqa.log" -backcountryCapture "$out" -backcountryParkQA > Logs/parkqa-startup.log
    grep -E '^Capture |^PARKQA' Logs/parkqa.log
    grep -q '^PARKQA PASSED' Logs/parkqa.log
}

lodqa_run() {
    local out="${2:-$PWD/Captures/LodQA}"
    mkdir -p "$out"
    Builds/Backcountry.app/Contents/MacOS/Backcountry -screen-fullscreen 0 -screen-width 1280 -screen-height 720 \
        -logFile "$PWD/Logs/lodqa.log" -backcountryCapture "$out" -backcountryLodQA > Logs/lodqa-startup.log
    grep -E '^Capture |^LODQA' Logs/lodqa.log
    grep -q '^LODQA PASSED' Logs/lodqa.log
}

worldqa_run() {
    local out="${2:-$PWD/Captures/WorldQA}"
    mkdir -p "$out"
    Builds/Backcountry.app/Contents/MacOS/Backcountry -screen-fullscreen 0 -screen-width 1280 -screen-height 720 \
        -logFile "$PWD/Logs/worldqa.log" -backcountryCapture "$out" -backcountryWorldQA > Logs/worldqa-startup.log
    grep -E '^Capture |^WORLDQA' Logs/worldqa.log
    grep -q '^WORLDQA PASSED' Logs/worldqa.log
}

bench_run() {
    local width="${2:-1920}"
    local height="${3:-1080}"
    local preset="${4:-2}"
    local extra="${5:-}"
    Builds/Backcountry.app/Contents/MacOS/Backcountry -screen-fullscreen 0 -screen-width "$width" -screen-height "$height" \
        -logFile "$PWD/Logs/bench.log" -backcountryCapture "$PWD/Captures" -backcountryBench -backcountryPreset "$preset" $extra > Logs/bench-startup.log
    grep -E '^BENCH' Logs/bench.log
    grep -q '^BENCH COMPLETE' Logs/bench.log
}

perfbench_run() {
    local width="${2:-1920}"
    local height="${3:-1080}"
    local preset="${4:-0}"
    shift 4 2>/dev/null || shift $# 2>/dev/null || true
    mkdir -p Captures/PerfBench
    Builds/Backcountry.app/Contents/MacOS/Backcountry -screen-fullscreen 0 -screen-width "$width" -screen-height "$height" \
        -logFile "$PWD/Logs/perfbench_${preset}.log" -backcountryCapture "$PWD/Captures/PerfBench" \
        -backcountryPerfBench -backcountryPreset "$preset" "$@" > Logs/perfbench-startup.log
    grep -E '^PERFBENCH' "Logs/perfbench_${preset}.log"
    grep -q '^PERFBENCH COMPLETE' "Logs/perfbench_${preset}.log"
}

endurance_run() {
    local minutes="${2:-30}"
    local width="${3:-1920}"
    local height="${4:-1080}"
    local preset="${5:-4}"
    shift 5 2>/dev/null || shift $# 2>/dev/null || true
    mkdir -p Captures/Endurance
    Builds/Backcountry.app/Contents/MacOS/Backcountry -screen-fullscreen 0 -screen-width "$width" -screen-height "$height" \
        -logFile "$PWD/Logs/endurance_${preset}.log" -backcountryCapture "$PWD/Captures/Endurance" \
        -backcountryEndurance "$minutes" -backcountryPreset "$preset" "$@" > Logs/endurance-startup.log
    grep -E '^PERFBENCH INIT|^ENDURANCE' "Logs/endurance_${preset}.log"
    grep -q '^ENDURANCE COMPLETE' "Logs/endurance_${preset}.log"
}

goldrun_run() {
    local width="${2:-1920}"
    local height="${3:-1080}"
    local preset="${4:-4}"
    shift 4 2>/dev/null || shift $# 2>/dev/null || true
    mkdir -p Captures/GoldRun
    Builds/Backcountry.app/Contents/MacOS/Backcountry -screen-fullscreen 0 -screen-width "$width" -screen-height "$height" \
        -logFile "$PWD/Logs/goldrun_${preset}.log" -backcountryCapture "$PWD/Captures/GoldRun" \
        -backcountryGoldRun -backcountryPreset "$preset" "$@" > Logs/goldrun-startup.log
    grep -E '^PERFBENCH INIT|^GOLDRUN' "Logs/goldrun_${preset}.log"
    grep -q '^GOLDRUN COMPLETE' "Logs/goldrun_${preset}.log"
}

case "${1:-}" in
    import) editor import -nographics -quit ;;
    test) test_skiing ;;
    play) test_play ;;
    build) build_mac ;;
    capture) capture_run ;;
    scenic) scenic_run "$@" ;;
    pov) pov_run "$@" ;;
    movieqa)
        Builds/Backcountry.app/Contents/MacOS/Backcountry -screen-fullscreen 0 -screen-width 1280 -screen-height 720 \
            -logFile "$PWD/Logs/movieqa.log" -backcountryCapture "$PWD/Captures" -backcountryMovieQA > Logs/movieqa-startup.log
        grep '^MOVIEQA PASSED' Logs/movieqa.log ;;
    envqa) envqa_run "$@" ;;
    rockqa) rockqa_run "$@" ;;
    mechqa) mechqa_run "$@" ;;
    parkqa) parkqa_run "$@" ;;
    lodqa) lodqa_run "$@" ;;
    worldqa) worldqa_run "$@" ;;
    bench) bench_run "$@" ;;
    perfbench) perfbench_run "$@" ;;
    endurance) endurance_run "$@" ;;
    goldrun) goldrun_run "$@" ;;
    profile) profile_run ;;
    review) python3 Tools/review.py ;;
    verify) test_skiing; test_play; build_mac; capture_run; python3 Tools/review.py ;;
    *) echo 'Usage: Tools/unity.sh import|test|play|build|capture|scenic|pov|movieqa|envqa|lodqa|worldqa|bench|perfbench|endurance|goldrun|profile|review|verify' >&2; exit 2 ;;
esac
