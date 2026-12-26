import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { claveLinea, estaLibre, type Cartera, type LineaCartera, type SentidoCartera } from "../lib/operaciones";
import { marcarFilas } from "./MarcaFilas";
import { Modal } from "./Modal";
import { TablaCartera } from "./TablaCartera";

/** Selecciona vencimientos pendientes para añadirlos a un cobro o un pago. */
export function SelectorVencimientos({ sentido, tercero, incluidos, admite, onElegir, onCerrar }: {
  sentido: SentidoCartera;
  /** Se proponen los suyos. Null: todos. */
  tercero: { id: string; nombre: string } | null;
  /** Los que ya están (`claveLinea`). */
  incluidos: Set<string>;
  /** Los que se pueden añadir. Sin ella, todos. */
  admite?: (l: LineaCartera) => boolean;
  onElegir: (lineas: LineaCartera[]) => void;
  onCerrar: () => void;
}) {
  const [soloSuyos, setSoloSuyos] = useState(!!tercero);
  const [texto, setTexto] = useState("");
  const [cartera, setCartera] = useState<Cartera | null>(null);
  const [error, setError] = useState("");
  const [elegidos, setElegidos] = useState<Set<string>>(new Set());
  const suyo = soloSuyos ? tercero?.id : undefined;
  useEffect(() => {
    let vigente = true;
    const espera = setTimeout(() => {
      const q = new URLSearchParams({ sentido, ...(suyo && { tercero: suyo }), ...(texto.trim() && { texto: texto.trim() }) });
      api.get<Cartera>(`/tesoreria/cartera?${q}`).then((c) => vigente && setCartera(c)).catch((e: Error) => vigente && setError(e.message));
    }, texto ? 250 : 0);
    return () => { vigente = false; clearTimeout(espera); };
  }, [sentido, suyo, texto]);
  const lineas = useMemo(() => (cartera?.lineas ?? []).filter((l) => !incluidos.has(claveLinea(l)) && (!admite || admite(l))), [cartera, incluidos, admite]);
  const marcar = useCallback((claves: string[], marcado: boolean) => setElegidos((e) => marcarFilas(e, claves, marcado)), []);

  return (
    <Modal titulo="Añadir vencimientos" ancho={980} textoGuardar="Añadir" onCerrar={onCerrar} onGuardar={() => {
      const suyos = lineas.filter((l) => elegidos.has(claveLinea(l)));
      if (suyos.length === 0) throw new Error("Selecciona al menos un vencimiento.");
      onElegir(suyos);
    }}>
      <div className="acciones-lista filtros-lista">
        <input className="buscador" type="search" aria-label="Buscar vencimientos" placeholder="Buscar" value={texto} onChange={(e) => setTexto(e.target.value)} />
        {tercero && <label className="casilla"><input type="checkbox" checked={soloSuyos} onChange={(e) => setSoloSuyos(e.target.checked)} /> Solo de {tercero.nombre}</label>}
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {!cartera && !error && <p className="muted">Cargando…</p>}
      {cartera && <TablaCartera sentido={sentido} lineas={lineas} elegidos={elegidos} onMarcar={marcar} onFila={(l) => estaLibre(l) && marcar([claveLinea(l)], !elegidos.has(claveLinea(l)))} />}
    </Modal>
  );
}
