import { createContext, useCallback, useContext, useEffect, useRef, useState, type ReactNode } from "react";
import { escucharAvisos } from "./api";

type Tipo = "ok" | "err" | "";
interface Mensaje { id: number; texto: string; tipo: Tipo; }

const ContextoToast = createContext<(texto: string, tipo?: Tipo) => void>(() => {});

const estiloCaja = {
  background: "var(--surface)",
  border: "1px solid var(--line)",
  borderRadius: 12,
  padding: "12px 16px",
  boxShadow: "var(--shadow)",
  maxWidth: 380,
} as const;

/**
 * Mensajes flotantes: los de confirmación o error se van solos; los avisos que devuelve la API en una operación
 * hecha (cabecera X-Avisos, p. ej. «El cliente X tiene un aviso en ventas: …») se quedan hasta que se cierran,
 * porque son algo que quien opera tiene que leer.
 */
export function ProveedorToast({ children }: { children: ReactNode }) {
  const [mensajes, setMensajes] = useState<Mensaje[]>([]);
  const [avisos, setAvisos] = useState<Mensaje[]>([]);
  const contador = useRef(0);
  const relojes = useRef(new Set<ReturnType<typeof setTimeout>>());

  const toast = useCallback((texto: string, tipo: Tipo = "") => {
    const id = ++contador.current;
    setMensajes((a) => [...a, { id, texto, tipo }]);
    const reloj = setTimeout(() => {
      relojes.current.delete(reloj);
      setMensajes((a) => a.filter((x) => x.id !== id));
    }, 2800);
    relojes.current.add(reloj);
  }, []);
  useEffect(() => {
    const suyos = relojes.current;
    return () => suyos.forEach(clearTimeout);
  }, []);

  useEffect(
    () =>
      escucharAvisos((textos) =>
        setAvisos((actuales) => {
          // El mismo aviso repetido (varias operaciones seguidas con el mismo tercero) se muestra una vez.
          const nuevos = textos.filter((t) => !actuales.some((a) => a.texto === t));
          return [...actuales, ...nuevos.map((texto) => ({ id: ++contador.current, texto, tipo: "" as Tipo }))];
        }),
      ),
    [],
  );

  const cerrar = (id: number) => setAvisos((a) => a.filter((x) => x.id !== id));

  return (
    <ContextoToast.Provider value={toast}>
      {children}
      <div style={{ position: "fixed", bottom: 20, right: 20, display: "flex", flexDirection: "column", gap: 8, zIndex: 1000 }}>
        {avisos.map((a) => (
          <div key={a.id} role="alert" className="aviso-operacion" style={{ ...estiloCaja, borderLeft: "4px solid var(--warn)", display: "flex", gap: 12, alignItems: "flex-start" }}>
            <span style={{ flex: 1 }}>
              <strong style={{ display: "block", marginBottom: 2 }}>Aviso</strong>
              {a.texto}
            </span>
            <button type="button" className="btn small ghost" aria-label="Cerrar aviso" onClick={() => cerrar(a.id)}>✕</button>
          </div>
        ))}
        {mensajes.map((a) => (
          <div
            key={a.id}
            role="status"
            style={{ ...estiloCaja, borderLeft: `4px solid ${a.tipo === "err" ? "var(--neg)" : a.tipo === "ok" ? "var(--pos)" : "var(--accent)"}` }}
          >
            {a.texto}
          </div>
        ))}
      </div>
    </ContextoToast.Provider>
  );
}

export function useToast() {
  return useContext(ContextoToast);
}
