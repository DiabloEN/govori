#!/bin/bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"
REVISION=db69d06eeeab4f46da15030a80d539efb4503ca8
if [[ ! -d .build/ffmpeg/.git ]]; then git clone --depth 1 --branch n7.1.1 https://github.com/FFmpeg/FFmpeg.git .build/ffmpeg; fi
[[ "$(git -C .build/ffmpeg rev-parse HEAD)" == "$REVISION" ]] || { echo 'Unexpected FFmpeg revision' >&2; exit 1; }
mkdir -p .build/ffmpeg-build
cd .build/ffmpeg-build
if [[ ! -f config.h ]] || ! grep -q "CONFIG_AVI_DEMUXER 1" config_components.h; then
 ../ffmpeg/configure --arch=arm64 --target-os=darwin --cc=clang --disable-autodetect --disable-network --disable-everything --disable-doc --disable-debug --enable-small --enable-ffmpeg --enable-protocol=file --enable-demuxer=avi,mov,matroska,ogg,wav,aiff,mp3,flac,aac,asf,mpegts,mpegps,ac3,eac3,amr,ape,caf --enable-parser=aac,aac_latm,ac3,dca,flac,mpegaudio,opus,vorbis --enable-decoder=aac,aac_fixed,aac_latm,ac3,eac3,alac,flac,mp3,mp3float,mp2,mp2float,mp1,mp1float,opus,vorbis,pcm_s16le,pcm_s24le,pcm_s32le,pcm_f32le,pcm_f64le,pcm_s16be,pcm_s24be,pcm_s32be,pcm_f32be,pcm_f64be,pcm_u8,pcm_alaw,pcm_mulaw,wmav1,wmav2,wmapro,wmavoice,amrnb,amrwb,dca,ape,adpcm_ima_wav,adpcm_ms --enable-filter=aresample,aformat,anull --enable-encoder=pcm_s16le --enable-muxer=wav,segment,caf,matroska --extra-cflags=-mmacosx-version-min=14.0 --extra-ldflags=-mmacosx-version-min=14.0
fi
make -j 4 ffmpeg
