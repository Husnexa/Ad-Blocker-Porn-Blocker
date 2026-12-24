"""Makes the names for lists/adult/sites.bin.
Usage: py -I adult_list.py <StevenBlack porn-only hosts> <BlockList Project porn.txt> <known-sites.txt> <out.txt>
Then:  AdBlocker.Probe --pack <out.txt> lists/adult/sites.bin
"""
import collections, re, sys

NAME = re.compile(r'(?:[a-z0-9_-]{1,63}\.)+[a-z0-9-]{2,63}')
ADULT = re.compile(r'sex|porn|xxx|xnxx|hamster|nud|fuck|erom|tube|booru|cam|girl|milf|escort')
# Places where anyone can have a page: never as a whole, only the pages below them.
SHARED = set('blogspot.com wordpress.com tumblr.com vk.com ok.ru deviantart.com b-cdn.net fc2.com online.fr free.fr '
             'itch.io mmm.page weebly.com wixsite.com github.io netlify.app vercel.app pages.dev web.app amazonaws.com '
             'cloudfront.net akamaihd.net fastly.net blogger.com medium.com substack.com carrd.co linktr.ee '
             'reddit.com redd.it x.com twitter.com 9gag.com imgur.com discord.com t.me archive.org'.split())

def read(path):
    names = set()
    for line in open(path, encoding='utf-8', errors='replace'):
        words = line.split('#')[0].split()
        if words:
            name = words[-1].lower().strip('.').removeprefix('www.')
            if NAME.fullmatch(name) and not re.fullmatch(r'[\d.]+', name) and name != 'localhost.localdomain':
                names.add(name)
    return names

def parents(name):
    parts = name.split('.')
    return ('.'.join(parts[i:]) for i in range(1, len(parts) - 1))

big, project, known = map(read, sys.argv[1:4])
names = big | project | known
below = collections.Counter(p for n in names for p in parents(n) if p in names)
shared = {n for n, count in below.items() if count >= 40 and n not in known and not ADULT.search(n)} | (SHARED & names)
names -= shared
names = {n for n in names if not any(p in names for p in parents(n))}
open(sys.argv[4], 'w', newline='\n').write('\n'.join(sorted(names)) + '\n')
print(len(names), 'names; left open as shared places:', ' '.join(sorted(shared)))
