import { useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { createManualBookRequest, type EbookFormat } from '../api/client.ts';

const FORMATS: readonly EbookFormat[] = ['Epub', 'Kepub', 'Azw3', 'Mobi', 'Pdf', 'Any'];

function parseFormat(value: string): EbookFormat {
  for (const fmt of FORMATS) {
    if (fmt === value) {
      return fmt;
    }
  }
  return 'Epub';
}

type ManualRequestPanelProps = {
  readonly defaultFormat: EbookFormat;
  readonly onCreated: (message: string) => void;
  readonly onClose: () => void;
};

export function ManualRequestPanel({ defaultFormat, onCreated, onClose }: ManualRequestPanelProps) {
  const queryClient = useQueryClient();
  const [title, setTitle] = useState('');
  const [author, setAuthor] = useState('');
  const [isbn13, setIsbn13] = useState('');
  const [preferredFormat, setPreferredFormat] = useState<EbookFormat>(defaultFormat);
  const [error, setError] = useState<string | null>(null);

  const mutation = useMutation({
    mutationFn: () =>
      createManualBookRequest({
        title,
        primaryAuthor: author,
        isbn13: isbn13.trim() || null,
        preferredFormat,
      }),
    onSuccess: (res) => {
      if (!res.ok) {
        setError(res.error.message);
        return;
      }
      void queryClient.invalidateQueries({ queryKey: ['requests'] });
      void queryClient.invalidateQueries({ queryKey: ['system', 'status'] });
      onCreated(`Manual request created for "${res.data.request.title}".`);
      onClose();
    },
  });

  return (
    <section className="card stack">
      <div className="row-head">
        <h2>Manual eBook Request</h2>
        <button type="button" className="btn btn-ghost" onClick={onClose}>
          Close
        </button>
      </div>
      <p className="muted small">
        Use this for indie, niche, or upcoming titles missing from Hardcover and Open Library.
      </p>

      {error && (
        <div className="alert-error" role="alert">
          {error}
        </div>
      )}

      <form
        className="stack"
        onSubmit={(e) => {
          e.preventDefault();
          setError(null);
          mutation.mutate();
        }}
      >
        <div className="grid-2">
          <label className="field">
            <span>Book title</span>
            <input
              type="text"
              required
              placeholder="e.g. A Practical Guide to ..."
              value={title}
              onChange={(e) => setTitle(e.target.value)}
            />
          </label>
          <label className="field">
            <span>Primary author</span>
            <input
              type="text"
              placeholder="Author name"
              value={author}
              onChange={(e) => setAuthor(e.target.value)}
            />
          </label>
        </div>

        <div className="grid-2">
          <label className="field">
            <span>ISBN-13 (optional)</span>
            <input
              type="text"
              placeholder="9780000000000"
              value={isbn13}
              onChange={(e) => setIsbn13(e.target.value)}
            />
          </label>
          <label className="field">
            <span>Preferred format</span>
            <select
              value={preferredFormat}
              onChange={(e) => setPreferredFormat(parseFormat(e.target.value))}
            >
              {FORMATS.map((fmt) => (
                <option key={fmt} value={fmt}>
                  {fmt}
                </option>
              ))}
            </select>
          </label>
        </div>

        <div className="row-actions">
          <button
            type="submit"
            className="btn btn-primary"
            disabled={!title.trim() || mutation.isPending}
          >
            Submit manual request
          </button>
        </div>
      </form>
    </section>
  );
}
