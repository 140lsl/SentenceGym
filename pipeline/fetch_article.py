#!/usr/bin/env python3
"""
句场自动化内容管道 · 文章抓取器

职责：从 RSS 源抓取最新文章，抽取正文，存档，并输出给上层 AI 分析。
只依赖 Python 标准库，无需 pip install。

用法：
    python fetch_article.py                      # 从默认 RSS 源抓最新一篇
    python fetch_article.py --list               # 列出各源最新文章标题+链接（不抓正文）
    python fetch_article.py --url <文章URL>      # 抓指定文章（用于微信公众号等直链）
    python fetch_article.py --source npr-science # 指定源

输出：JSON 到 stdout，字段见 README。原始文章同时存档到 data/archive/。
"""
import argparse
import hashlib
import html
import json
import os
import re
import sys
import urllib.request
from datetime import datetime
from pathlib import Path
from xml.etree import ElementTree as ET

USER_AGENT = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 SentenceGymBot/1.0"

# 默认的英文学习向 RSS 源（已验证网络可达；按适合拆句排序）
SOURCES = {
    "npr-science": "https://feeds.npr.org/1007/rss.xml",
    "npr-health": "https://feeds.npr.org/1009/rss.xml",
    "npr-education": "https://feeds.npr.org/1032/rss.xml",
    "npr-technology": "https://feeds.npr.org/1019/rss.xml",
    "npr-world": "https://feeds.npr.org/1004/rss.xml",
    "english-culture": "https://www.english-culture.com/rss",  # 英语文化短文，适合拆句
}

# 非 RSS 的 JSON 句源（每日一句类，单句精悍适合精标）
QUOTE_APIS = {
    "affirmation": "https://www.affirmations.dev/",  # 每日励志句
}

DATA_DIR = Path(
    os.environ.get("SENTENCEGYM_DATA_DIR")
    or Path(os.environ.get("LOCALAPPDATA", Path.home() / "AppData" / "Local")) / "SentenceGym"
)
ARCHIVE_DIR = DATA_DIR / "pipeline" / "archive"
SEEN_FILE = DATA_DIR / "pipeline" / "seen.json"


def fetch(url: str, timeout: int = 15, retries: int = 1) -> str:
    last = None
    for attempt in range(retries + 1):
        try:
            req = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
            with urllib.request.urlopen(req, timeout=timeout) as resp:
                raw = resp.read()
            for enc in ("utf-8", "gb18030", "latin-1"):
                try:
                    return raw.decode(enc)
                except UnicodeDecodeError:
                    continue
            return raw.decode("utf-8", errors="replace")
        except Exception as e:
            last = e
    raise last


def strip_tags(s: str) -> str:
    s = re.sub(r"<script[\s\S]*?</script>", " ", s, flags=re.I)
    s = re.sub(r"<style[\s\S]*?</style>", " ", s, flags=re.I)
    s = re.sub(r"<[^>]+>", " ", s)
    return html.unescape(re.sub(r"\s+", " ", s)).strip()


def parse_rss(xml_text: str) -> list[dict]:
    items = []
    root = ET.fromstring(xml_text)
    for node in root.iter("item"):
        title = (node.findtext("title") or "").strip()
        link = (node.findtext("link") or "").strip()
        desc = strip_tags(node.findtext("description") or "")
        # 正文可能在 content:encoded
        content = ""
        for child in node:
            if child.tag.endswith("encoded") or child.tag.endswith("content"):
                content = strip_tags(child.text or "")
                break
        items.append({
            "title": html.unescape(title),
            "url": link,
            "summary": desc,
            "content": content or desc,
        })
    return items


def guess_article_text(page_html: str) -> str:
    """从普通文章页粗暴抽取正文：取最长的 <p> 文本块拼接。"""
    paras = re.findall(r"<p[^>]*>([\s\S]*?)</p>", page_html, flags=re.I)
    texts = [strip_tags(p) for p in paras]
    texts = [t for t in texts if len(t) > 40]
    return "\n".join(texts)


def load_seen() -> dict:
    try:
        return json.loads(SEEN_FILE.read_text(encoding="utf-8"))
    except Exception:
        return {}


def mark_seen(key: str, title: str):
    seen = load_seen()
    seen[key] = {"title": title, "at": datetime.now().isoformat(timespec="seconds")}
    SEEN_FILE.parent.mkdir(parents=True, exist_ok=True)
    SEEN_FILE.write_text(json.dumps(seen, ensure_ascii=False, indent=2), encoding="utf-8")


def archive(title: str, url: str, text: str) -> str:
    ARCHIVE_DIR.mkdir(parents=True, exist_ok=True)
    stamp = datetime.now().strftime("%Y%m%d-%H%M%S")
    slug = re.sub(r"[^a-zA-Z0-9]+", "-", title)[:48].strip("-") or "article"
    path = ARCHIVE_DIR / f"{stamp}-{slug}.md"
    path.write_text(f"# {title}\n\n来源: {url}\n抓取: {datetime.now():%Y-%m-%d %H:%M}\n\n{text}\n", encoding="utf-8")
    return str(path)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--list", action="store_true", help="只列出各源最新文章")
    ap.add_argument("--url", help="直接抓指定文章 URL")
    all_sources = list(SOURCES.keys()) + list(QUOTE_APIS.keys())
    ap.add_argument("--source", default="npr-science", choices=all_sources)
    ap.add_argument("--count", type=int, default=3, help="每源列出条数")
    args = ap.parse_args()

    try:
        if args.source in QUOTE_APIS:
            raw = fetch(QUOTE_APIS[args.source], timeout=12)
            obj = json.loads(raw)
            text = obj.get("affirmation") or obj.get("value") or ""
            key = hashlib.md5(text.encode()).hexdigest()
            archived = archive(f"{args.source} quote", QUOTE_APIS[args.source], text)
            mark_seen(key, text[:60])
            print(json.dumps({
                "title": f"每日一句 · {args.source}",
                "url": QUOTE_APIS[args.source],
                "source": args.source,
                "text": text,
                "archived_to": archived,
                "is_new": True,
            }, ensure_ascii=False, indent=2))
            return 0

        if args.url:
            page = fetch(args.url)
            title = re.search(r"<title[^>]*>([\s\S]*?)</title>", page, flags=re.I)
            title = html.unescape(strip_tags(title.group(1))) if title else "未命名文章"
            text = guess_article_text(page)
            articles = [{"title": title, "url": args.url, "summary": "", "content": text}]
        else:
            feed = fetch(SOURCES[args.source])
            articles = parse_rss(feed)

        if not articles:
            print(json.dumps({"error": "未抓到任何文章"}, ensure_ascii=False))
            return 1

        if args.list:
            print(json.dumps({
                "source": args.url or args.source,
                "items": [{"title": a["title"], "url": a["url"], "summary": a["summary"][:160]} for a in articles[:args.count]]
            }, ensure_ascii=False, indent=2))
            return 0

        seen = load_seen()
        # 选第一篇没抓过的；都抓过则取最新一篇（由上层 AI 决定是否仍要分析）
        picked = next((a for a in articles if hashlib.md5(a["url"].encode()).hexdigest() not in seen), articles[0])

        text = picked["content"] or picked["summary"]
        # RSS 摘要太短时，回原页抓完整正文（NPR 等站点正文不在 feed 里）
        if len(text) < 500 and picked["url"].startswith("http"):
            try:
                page = fetch(picked["url"], timeout=12, retries=0)
                full = guess_article_text(page)
                if len(full) > len(text):
                    text = full
            except Exception:
                pass  # 原页不可达时仍用 RSS 摘要，摘要本身也够拆句
        # 控制长度：正文最多取 6000 字符，够拆 8-12 句
        text = text[:6000]
        key = hashlib.md5(picked["url"].encode()).hexdigest()
        archived = archive(picked["title"], picked["url"], text)
        mark_seen(key, picked["title"])

        print(json.dumps({
            "title": picked["title"],
            "url": picked["url"],
            "source": args.url or args.source,
            "text": text,
            "archived_to": archived,
            "is_new": key not in seen,
        }, ensure_ascii=False, indent=2))
        return 0

    except Exception as e:
        print(json.dumps({"error": f"{type(e).__name__}: {e}"}, ensure_ascii=False))
        return 1


if __name__ == "__main__":
    sys.exit(main())
