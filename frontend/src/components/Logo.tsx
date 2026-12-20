/** Logo de Core Evolution: «C» doble en azul marino sobre ámbar (estilo B). */
export function Logo({ tam = 34, titulo = "Core Evolution" }: { tam?: number; titulo?: string }) {
  return (
    <svg role="img" aria-label={titulo} width={tam} height={tam} viewBox="0 0 34 34" style={{ flex: "none", display: "block" }}>
      <rect width="34" height="34" rx="6" fill="#f2a93b" />
      <path d="M24 11.5a9 9 0 1 0 0 11" fill="none" stroke="#0f1a2a" strokeWidth="2.8" strokeLinecap="round" />
      <path d="M21 14.5a4.6 4.6 0 1 0 0 5" fill="none" stroke="#0f1a2a" strokeWidth="2.8" strokeLinecap="round" opacity="0.55" />
    </svg>
  );
}
