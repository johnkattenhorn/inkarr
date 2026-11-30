declare module 'foliate-js/view.js' {
  export type FoliateTocItem = {
    readonly label: string;
    readonly href: string;
    readonly subitems?: readonly FoliateTocItem[];
  };

  export type FoliateRelocateDetail = {
    readonly fraction?: number;
    readonly cfi?: string;
    readonly tocItem?: { readonly label?: string; readonly href?: string };
    readonly location?: {
      readonly current?: number;
      readonly next?: number;
      readonly total?: number;
    };
  };

  export type FoliateExternalLinkDetail = {
    readonly href?: string;
  };

  export type FoliateDataTransformDetail = {
    readonly name: string;
    data: string | Uint8Array | Blob | Promise<string | Uint8Array | Blob>;
    type: string | Promise<string>;
  };

  export type FoliateBook = {
    readonly toc?: readonly FoliateTocItem[];
    readonly metadata?: {
      readonly title?: string | Record<string, string>;
    };
    readonly transformTarget?: EventTarget;
    destroy?: () => void;
  };

  export type FoliateRenderer = HTMLElement & {
    setStyles?: (css: string) => void;
    next?: () => Promise<void>;
    prev?: () => Promise<void>;
  };

  export type FoliateViewElement = HTMLElement & {
    readonly book?: FoliateBook;
    readonly renderer?: FoliateRenderer;
    open(book: FoliateBook | File | Blob | string): Promise<void>;
    init(options: { lastLocation?: string; showTextStart?: boolean }): Promise<void>;
    goTo(target: string | number): Promise<void>;
    next(distance?: number): Promise<void>;
    prev(distance?: number): Promise<void>;
    close(): void;
  };

  export function makeBook(file: File | Blob | string): Promise<FoliateBook>;
}
