"""Runs the compiled shader programs of an installed game and this renderer's HLSL on the same made-up pixels and prints
how far apart they are. Exit code 1 when a line is further apart than it should be. Nothing of the games is stored.

    python compare.py --fallout4 "E:/SteamLibrary/steamapps/common/Fallout 4"
    python compare.py --fallout76 "D:/SteamLibrary/steamapps/common/Fallout76" --software
"""
import argparse
import pathlib
import sys

import fallout4
import fallout76
from direct3d import Bench
from pixels import Pixels
from programs import Fallout4Programs, Fallout76Programs

INCLUDES = "src/BethesdaMultitool/Core/Formats/Nif/Rendering/Gpu/Shaders/Include"


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--fallout4", help="folder of an installed Fallout 4")
    parser.add_argument("--fallout76", help="folder of an installed Fallout 76")
    parser.add_argument("--includes", default=pathlib.Path(__file__).parents[3] / INCLUDES,
                        help="folder of the .hlsli files")
    parser.add_argument("--software", action="store_true", help="use the software device instead of the graphics card")
    arguments = parser.parse_args()
    if not arguments.fallout4 and not arguments.fallout76:
        parser.error("name at least one game folder")
    good = True
    for install, game, reader in ((arguments.fallout4, fallout4, Fallout4Programs),
                                  (arguments.fallout76, fallout76, Fallout76Programs)):
        if install:
            good &= game.compare(Pixels(Bench(arguments.software), arguments.includes), reader(install))
    return 0 if good else 1


if __name__ == "__main__":
    sys.exit(main())
