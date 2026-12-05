import { Fragment, type ReactNode } from "react";

/**
 * Renders the Markdown of a legal document (GDPR_PLAN.md Phase 2): headings,
 * paragraphs, lists, block quotes, tables, rules, and **bold**, *italic*,
 * `code` and [links](https://…) inside them. Enough for docs/legal/, no
 * dependency, and no HTML: the text becomes React elements, so nothing in a
 * document — even one an admin pasted — can run as script. A link goes only
 * to http(s), mailto or a path on this site.
 */
export function Markdown({ source, className }: { source: string; className?: string }) {
  return <div className={className}>{blocks(source.replace(/\r\n/g, "\n").split("\n"))}</div>;
}

type Line = string;

function blocks(lines: Line[]): ReactNode[] {
  const out: ReactNode[] = [];
  let i = 0;
  let key = 0;

  while (i < lines.length) {
    const line = lines[i];

    if (line.trim() === "") {
      i++;
      continue;
    }

    const heading = /^(#{1,6})\s+(.*)$/.exec(line);
    if (heading) {
      const level = heading[1].length;
      out.push(<Heading key={key++} level={level}>{inline(heading[2])}</Heading>);
      i++;
      continue;
    }

    if (/^(-{3,}|\*{3,})\s*$/.test(line)) {
      out.push(<hr key={key++} className="my-6 border-mist" />);
      i++;
      continue;
    }

    if (line.startsWith(">")) {
      const quoted: Line[] = [];
      while (i < lines.length && lines[i].startsWith(">")) quoted.push(lines[i++].replace(/^>\s?/, ""));
      out.push(
        <blockquote key={key++} className="my-4 rounded-xl border border-marigold/40 bg-marigold/10 px-4 py-3 text-sm text-ink">
          {blocks(quoted)}
        </blockquote>,
      );
      continue;
    }

    if (line.trimStart().startsWith("|")) {
      const rows: Line[] = [];
      while (i < lines.length && lines[i].trimStart().startsWith("|")) rows.push(lines[i++]);
      out.push(<Table key={key++} rows={rows} />);
      continue;
    }

    const listItem = /^(\s*)([-*]|\d+\.)\s+/;
    if (listItem.test(line)) {
      const ordered = /^\s*\d+\./.test(line);
      const items: Line[][] = [];
      while (i < lines.length && lines[i].trim() !== "") {
        if (listItem.test(lines[i])) items.push([lines[i].replace(listItem, "")]);
        else if (/^\s+/.test(lines[i]) && items.length > 0) items[items.length - 1].push(lines[i].trim());
        else break;
        i++;
      }
      const List = ordered ? "ol" : "ul";
      out.push(
        <List key={key++} className={`my-3 space-y-1.5 pl-5 ${ordered ? "list-decimal" : "list-disc"}`}>
          {items.map((item, n) => (
            <li key={n}>{inline(item.join(" "))}</li>
          ))}
        </List>,
      );
      continue;
    }

    // A paragraph: consecutive lines up to a blank line or another block.
    const para: Line[] = [];
    while (
      i < lines.length &&
      lines[i].trim() !== "" &&
      !/^(#{1,6}\s|>|\s*\||\s*([-*]|\d+\.)\s+|(-{3,}|\*{3,})\s*$)/.test(lines[i])
    ) {
      para.push(lines[i++].trim());
    }
    out.push(
      <p key={key++} className="my-3 leading-relaxed">
        {inline(para.join(" "))}
      </p>,
    );
  }
  return out;
}

function Heading({ level, children }: { level: number; children: ReactNode }) {
  switch (level) {
    case 1:
      return <h1 className="mb-4 mt-2 text-2xl font-semibold tracking-tight text-ink">{children}</h1>;
    case 2:
      return <h2 className="mb-2 mt-8 text-lg font-semibold text-ink">{children}</h2>;
    case 3:
      return <h3 className="mb-2 mt-6 text-base font-semibold text-ink">{children}</h3>;
    default:
      return <h4 className="mb-1 mt-4 text-sm font-semibold text-ink">{children}</h4>;
  }
}

function cells(row: string): string[] {
  return row.trim().replace(/^\|/, "").replace(/\|$/, "").split("|").map((c) => c.trim());
}

function Table({ rows }: { rows: Line[] }) {
  const separator = rows.length > 1 && /^\s*\|?\s*:?-{2,}/.test(rows[1]);
  const head = separator ? cells(rows[0]) : null;
  const body = (separator ? rows.slice(2) : rows).map(cells);
  return (
    <div className="my-4 overflow-x-auto rounded-xl border border-mist">
      <table className="w-full text-left text-sm">
        {head && (
          <thead className="bg-fog">
            <tr>
              {head.map((c, n) => (
                <th key={n} className="px-3 py-2 font-semibold text-ink">
                  {inline(c)}
                </th>
              ))}
            </tr>
          </thead>
        )}
        <tbody className="divide-y divide-mist">
          {body.map((r, n) => (
            <tr key={n}>
              {r.map((c, m) => (
                <td key={m} className="px-3 py-2 align-top">
                  {inline(c)}
                </td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

const SAFE_HREF = /^(https?:\/\/|mailto:|\/(?!\/)|#)/i;

/** **bold**, *italic*, `code`, [text](href); everything else is text. */
function inline(text: string): ReactNode {
  const parts: ReactNode[] = [];
  const pattern = /(\*\*([^*]+)\*\*|\*([^*]+)\*|`([^`]+)`|\[([^\]]+)\]\(([^)\s]+)\))/g;
  let last = 0;
  let n = 0;
  for (let m = pattern.exec(text); m; m = pattern.exec(text)) {
    if (m.index > last) parts.push(text.slice(last, m.index));
    if (m[2] !== undefined) parts.push(<strong key={n++} className="font-semibold text-ink">{inline(m[2])}</strong>);
    else if (m[3] !== undefined) parts.push(<em key={n++}>{inline(m[3])}</em>);
    else if (m[4] !== undefined) parts.push(<code key={n++} className="rounded bg-fog px-1 font-mono text-[0.85em]">{m[4]}</code>);
    else if (SAFE_HREF.test(m[6])) {
      parts.push(
        <a key={n++} href={m[6]} className="font-medium text-leash hover:underline" rel="noreferrer">
          {m[5]}
        </a>,
      );
    } else parts.push(m[5]);
    last = m.index + m[0].length;
  }
  if (last < text.length) parts.push(text.slice(last));
  return parts.map((p, k) => <Fragment key={k}>{p}</Fragment>);
}
