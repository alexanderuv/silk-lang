#!/usr/bin/env python3
"""Proves that a change only moves whole methods between files of the same class or struct.

usage: scripts/move-only.py <base> [<head>]

Methods are the only thing that may move, because neither their order nor their file means anything to the compiler.
Take the methods out of the changed files, and the rest has to be the same text as before. A method moves only
between files of one project with the same 'using' lines, and its text stays the same. A file that is not laid out
plainly, or has text in it that could be mistaken for code, counts as one piece that may not change at all.

Beside that, a file may be new or gone when it holds only 'using' lines, the namespace and an empty part of the class
that is declared the same way in another file, and a file without partial types may have another name or folder in
the same project.
"""
import re
import subprocess
import sys
from collections import Counter
from dataclasses import dataclass, field

# One type in a file-scoped namespace, with its braces at the start of a line.
FILE = re.compile(r"(?P<usings>(?:using (?:static )?[\w.]+;\n)*)\n?namespace (?P<namespace>[\w.]+);\n\n"
                  r"(?P<comment>(?:///[^\n]*\n)*)(?P<header>(?:[a-z]+ )*(?P<type>(?:class|struct) \w+(?:<[^>\n]*>)?)[^\n]*\n(?:    [^\n]*\n)*)"
                  r"\{\n(?P<body>.*)\n\}\n", re.S)
EMPTY_PART = re.compile(r"(?:[a-z]+ )*partial (?:class|struct) \w+(?:<[^>\n]*>)?\n")
SIGNATURE = re.compile(r"    (?:(?:public|internal|protected|private|static|override|virtual|abstract|sealed|async|readonly|unsafe|new) )*"
                       r"(?!(?:class|struct|record|interface|enum|delegate|event|const|extern|partial|return|public|internal|private|protected|static)\b)"
                       r"(?:[\w.]+(?:<[^()=;{]*(?:\([^()=;{]*\)[^()=;{]*)?>)?|\([^()=;{]*\))[?\[\]]* \w+(?:<[\w, ]+>)?\(.*")
NOT_PLAIN = re.compile(r'"""|@"|@\$"|/\*|\r|^\s*#', re.M)


@dataclass
class SourceFile:
    """A file, taken apart into its methods and the rest."""
    rest: str
    methods: Counter = field(default_factory=Counter)
    empty_part: str | None = None
    """The namespace and header, when there is nothing in the file beside its methods."""


def git(*arguments):
    return subprocess.run(["git", *arguments], check=True, capture_output=True).stdout.decode("utf-8")


def is_method(member):
    """Whether the member is one method: comments and attributes, then a signature with a block or an expression."""
    lines = member.split("\n")
    start = next((i for i, line in enumerate(lines) if not re.fullmatch(r"    (?://.*|\[.*\])", line)), None)
    if start is None or not SIGNATURE.fullmatch(lines[start]) or "" in lines[:start]:
        return False
    outer = [line for line in lines[start + 1:] if line and not line.startswith("     ")]
    if outer == ["    {", "    }"]:
        return lines[-1] == "    }" and ";" not in "".join(lines[start:lines.index("    {")])
    # An expression, which a 'switch' may continue with a block. Only its end may have a ';' that isn't deep inside it,
    # because another member could follow.
    has_more = ";" in "".join(line for line in [*lines[start:-1], lines[-1][:-1]] if not line.startswith(" " * 9))
    return outer in ([], ["    {", "    };"]) and lines[-1].endswith(";") and not has_more and "=>" in "\n".join(lines[start:])


def take_apart(text, project):
    match = FILE.fullmatch(text)
    if not match or NOT_PLAIN.search(text) or not re.match(r"(?!.*\bfile )(?:[a-z]+ )*partial ", match["header"]):
        return SourceFile(text)
    members = re.split(r"\n\n(?=    \S)", match["body"])
    # A line at the start belongs to another type, a brace after a blank line to the member before it, and an attribute
    # or comment apart from its member to whatever comes next.
    if re.search(r"^\S", match["body"], re.M) or any(
            member.startswith("    }") or re.fullmatch(r"\s*(?://|\[).*", member.split("\n")[-1]) for member in members):
        return SourceFile(text)
    home = (project, match["usings"], match["namespace"], match["type"])
    others = [member for member in members if not is_method(member)]
    is_empty = not "".join(others).strip() and not match["comment"] and EMPTY_PART.fullmatch(match["header"])
    return SourceFile(
        rest=text[:match.start("body")] + "\n\n".join(others) + text[match.end("body"):],
        methods=Counter((home, member) for member in members if is_method(member)),
        empty_part=f"namespace {match['namespace']};\n\n{match['header']}{{\n" if is_empty else None)


def project_of(path, projects):
    """The folder of the project that compiles the file, or None. A build leaves out some folders."""
    folders = path.split("/")[:-1]
    if any(folder.startswith(".") or folder in ("bin", "obj") for folder in folders):
        return None
    return next((folder for i in range(len(folders), 0, -1) if (folder := "/".join(folders[:i])) in projects), None)


def read(revision, paths):
    projects = {path.rpartition("/")[0] for path in git("ls-tree", "-r", "--name-only", revision).splitlines() if path.endswith(".csproj")}
    files = {}
    for path in paths:
        if project := project_of(path, projects):
            files[path] = (project, take_apart(git("show", f"{revision}:{path}"), project))
    return files


def has_other_part(empty_part, project, base, head):
    """Whether a file that is there before and after declares the class with the same header in the same namespace."""
    namespace, _, header, *_ = empty_part.split("\n")

    def parts(revision):
        lines = [option for line in (namespace, header) for option in ("-e", "^" + re.sub(r"([.\[\]])", r"\\\1", line) + "$")]
        found = subprocess.run(["git", "grep", "-l", "--all-match", *lines, revision, "--", f"{project}/*.cs"], check=False, capture_output=True, text=True)
        if found.returncode > 1:
            sys.exit(found.stderr)
        return {line.removeprefix(f"{revision}:") for line in found.stdout.splitlines()}

    return bool(parts(base) & parts(head))


def find_differences(base, head):
    """Returns what is more than a move of methods."""
    raw = [line.split("\t") for line in git("diff", "--raw", "--no-renames", "--no-abbrev", base, head).splitlines()]
    changes = [(entry.split()[-1], entry.split()[0].lstrip(":"), entry.split()[1], path) for entry, path in raw]
    differences = [f"{path}: is not a C# file" for *_, path in changes if not path.endswith(".cs")]
    differences += [f"{path}: has another mode" for status, old, new, path in changes if (status == "M" and old != new) or (status == "A" and new != "100644")]
    if differences or not changes:
        return differences or ["nothing changed"], 0

    before = read(base, [path for status, *_, path in changes if status != "A"])
    after = read(head, [path for status, *_, path in changes if status != "D"])
    differences += [f"{path}: belongs to no project" for *_, path in changes if path not in before and path not in after]

    # A whole file under another name.
    for path in after.keys() - before.keys():
        old = next((old for old in before.keys() - after.keys() if before[old] == after[path]), None)
        if old and not re.search(r"\bpartial\b", after[path][1].rest):
            del before[old], after[path]

    for path in sorted(before.keys() | after.keys()):
        if path in before and path in after:
            if before[path][1].rest != after[path][1].rest:
                differences.append(f"{path}: something other than a method changed")
            continue
        project, file = before.get(path) or after[path]
        if not file.empty_part or not has_other_part(file.empty_part, project, base, head):
            differences.append(f"{path}: is {'gone' if path in before else 'new'} and is not just an empty part of a class that is declared the same way elsewhere")

    count = lambda files: sum((file.methods for _, file in files.values()), Counter())
    for verb, methods in (("gone or changed", count(before) - count(after)), ("new or changed", count(after) - count(before))):
        for (_, method) in methods:
            differences.append(f"{verb}: {next(line.strip() for line in method.split(chr(10)) if SIGNATURE.fullmatch(line))[:140]}")
    return differences, count(after).total()


def main():
    if len(sys.argv) not in (2, 3):
        sys.exit(__doc__)
    head = git("rev-parse", sys.argv[2] if len(sys.argv) == 3 else "HEAD").strip()
    base = git("merge-base", sys.argv[1], head).strip()
    differences, methods = find_differences(base, head)
    if differences:
        print("\n".join(differences))
        sys.exit(f"NOT PROVEN to be move only: {len(differences)} differences")
    print(f"MOVE ONLY: {methods} methods in the changed files, {base}..{head}")


if __name__ == "__main__":
    main()
