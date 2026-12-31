#!/usr/bin/env python
"""Makes the files that ReleasedSpeed reads: one star field in every sample type, plain and tile-compressed.

usage: python tools/ReleasedSpeed/make-files.py <folder>

Requires astropy, as tools/make-tilecompress-fixtures.py does. The same numbers come out on every machine.
"""
import os
import sys

import numpy as np
from astropy.io import fits

if len(sys.argv) != 2:
    sys.exit(__doc__)
folder = sys.argv[1]
os.makedirs(folder, exist_ok=True)

SIDE = 2048
rng = np.random.default_rng(20261231)
# A sky with noise on it and stars of a few pixels, which is what the codecs were made for.
sky = rng.normal(1200.0, 22.0, (SIDE, SIDE))
y, x = np.mgrid[-4:5, -4:5]
star = np.exp(-(x * x + y * y) / 4.5)
for cy, cx, peak in zip(rng.integers(8, SIDE - 8, 1500), rng.integers(8, SIDE - 8, 1500), rng.uniform(100.0, 28000.0, 1500)):
    sky[cy - 4:cy + 5, cx - 4:cx + 5] += peak * star
sky = np.clip(sky, 0, 32000)


def plain(name, data, **cards):
    hdu = fits.PrimaryHDU(data)
    for key, value in cards.items():
        hdu.header[key] = value
    hdu.writeto(os.path.join(folder, f"plain-{name}.fits"), overwrite=True)


plain("u8", (sky / 126).astype(np.uint8))
plain("i16", sky.astype(np.int16))
plain("u16", sky.astype(np.uint16))
plain("i32", (sky * 1000).astype(np.int32))
plain("i64", (sky * 1000).astype(np.int64))
plain("f32", sky.astype(np.float32))
plain("f32-scaled", (sky / 65535).astype(np.float32), BSCALE=65535.0, BZERO=0.5)
plain("f64", sky.astype(np.float64))


def compressed(name, data, kind, **how):
    fits.HDUList([fits.PrimaryHDU(), fits.CompImageHDU(data=data, compression_type=kind, **how)]).writeto(
        os.path.join(folder, f"{name}.fz"), overwrite=True)


compressed("rice-i16", sky.astype(np.int16), "RICE_1")
compressed("rice-i32", (sky * 10).astype(np.int32), "RICE_1")
compressed("rice-f32", sky.astype(np.float32), "RICE_1", quantize_method=-1)
compressed("rice-f32-dither", sky.astype(np.float32), "RICE_1", quantize_method=1, dither_seed=1)
compressed("gzip1-i16", sky.astype(np.int16), "GZIP_1")
compressed("gzip2-i16", sky.astype(np.int16), "GZIP_2")
compressed("gzip2-i32", (sky * 10).astype(np.int32), "GZIP_2")
compressed("gzip2-f32", sky.astype(np.float32), "GZIP_2", quantize_level=0.0)
compressed("plio-mask", (sky > 1300).astype(np.int16), "PLIO_1")
