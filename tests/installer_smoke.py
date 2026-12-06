"""Run the built installer only against disposable game folders."""
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import zipfile


def main(setup):
    release = setup.with_name(setup.name.replace("_Setup.exe", ".zip"))
    with zipfile.ZipFile(release) as archive:
        payload = {n.replace("\\", "/").split("/", 1)[1]: archive.read(n)
                   for n in archive.namelist()
                   if n.replace("\\", "/").startswith("NsgpWheel/") and not n.endswith(("/", "\\"))}
    images = {"docs/images/" + p.name for p in
              (Path(__file__).resolve().parents[1] / "docs" / "images").glob("*.png")}
    assert set(payload) == {"NsgpWheel.dll", "NsgpDirectInput.dll", "README.md"} | images
    assert payload["README.md"] == (Path(__file__).resolve().parents[1] / "README.md").read_bytes()

    def install(folder, success=True):
        log = folder.parent / "setup.log"
        result = subprocess.run([str(setup), "/VERYSILENT", "/SUPPRESSMSGBOXES",
                                 "/NORESTART", "/LOG=" + str(log),
                                 "/DIR=" + str(folder)], timeout=40)
        assert (result.returncode == 0) == success, log.read_text(encoding="utf-8-sig")[-3000:]

    def check_mod(root):
        for name, expected in payload.items():
            assert (root / "plugins" / "NsgpWheel" / name).read_bytes() == expected

    with tempfile.TemporaryDirectory(prefix="wheel installer ", dir=setup.parent) as temp:
        root = Path(temp)
        game = root / "Game"
        game.mkdir()
        install(game, False)
        (game / "NSGP.exe").touch()
        (game / "NSGP_Data").mkdir()
        install(game)
        loader = game / "BepInEx"
        config = game / "doorstop_config.ini"
        check_mod(loader)
        assert (game / "winhttp.dll").is_file()
        assert (loader / "licenses" / "UnityDoorstop-4.3.0-source.zip").is_file()

        for section, key, relative in [("General", "target_assembly", True),
                                       ("UnityDoorstop", "targetAssembly", False)]:
            custom = (game if relative else root) / "Shared mods"
            loader.rename(custom)
            shutil.rmtree(custom / "plugins")
            target = custom / "core" / "BepInEx.Preloader.dll"
            path = target.relative_to(game) if relative else target
            contents = f'[{section}]\nenabled=true\n{key} = "{path}"\n'
            config.write_text(contents)
            install(game)
            check_mod(custom)
            assert config.read_text() == contents
            assert not loader.exists()
            custom.rename(loader)

        config.write_text("[General]\ntarget_assembly=OtherLoader.dll\n")
        before = config.read_bytes()
        install(game, False)
        assert config.read_bytes() == before
        config.unlink()
        install(game, False)
        assert not config.exists()
    print("Passed clean install, custom relative and absolute loader paths, and conflict checks")


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(strict=True))
