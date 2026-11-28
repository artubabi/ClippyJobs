// Types for files that specs import with the esbuild `loader` import attribute
// (`with { loader: 'text' }` gives a string, `with { loader: 'binary' }` the bytes).
declare module '*.html' {
  const content: string;
  export default content;
}

declare module '*.svg' {
  const content: string;
  export default content;
}

declare module '*.ico' {
  const content: Uint8Array;
  export default content;
}

declare module '*.png' {
  const content: Uint8Array;
  export default content;
}
