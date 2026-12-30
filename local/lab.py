"""What the scripts here share."""

import subprocess


class Problem(SystemExit):
    """Ends the script and says why."""


def run(*command: str, text: str | None = None) -> str:
    done = subprocess.run(command, input=text, capture_output=True, text=True, check=False)
    if done.returncode != 0:
        raise Problem(f"{' '.join(command)}\n{done.stderr.strip()}")
    return done.stdout
