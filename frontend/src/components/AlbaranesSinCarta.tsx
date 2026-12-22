import { useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import type { AlbaranSinCarta } from "../lib/cartasPorte";
import { cantidad, fecha } from "../lib/format";
import { haceUnMes } from "../lib/hoy";
import { Modal } from "./Modal";

/** Elige el albarán de venta del que sale una carta de porte, entre los que aún no la tienen. */
export function AlbaranesSinCarta({ onElegir, onCerrar }: { onElegir: (albaran: AlbaranSinCarta) => void; onCerrar: () => void }) {
  const [desde, setDesde] = useState(haceUnMes);
  const [albaranes, setAlbaranes] = useState<AlbaranSinCarta[] | null>(null);
  const [error, setError] = useState("");
  const [busqueda, setBusqueda] = useState("");

  useEffect(() => {
    if (!desde) return;
    let vigente = true;
    setError("");
    api.get<AlbaranSinCarta[]>(`/cartas-porte/albaranes?desde=${desde}`)
      .then((r) => vigente && setAlbaranes(r ?? []))
      .catch((e: Error) => vigente && setError(e.message || "No se pudieron leer los albaranes."));
    return () => {
      vigente = false;
    };
  }, [desde]);

  const visibles = useMemo(() => {
    const q = busqueda.trim().toLowerCase();
    return (albaranes ?? []).filter((a) => !q || [a.numeroCompleto, a.referencia, a.clienteNombre, a.direccionEnvio, a.transportistaNombre].some((v) => (v ?? "").toLowerCase().includes(q)));
  }, [albaranes, busqueda]);

  return (
    <Modal titulo="Albaranes sin carta de porte" onCerrar={onCerrar} ancho={860}>
      <div className="filtros-dialogo">
        <label>
          <span>Desde</span>
          <input type="date" aria-label="Albaranes desde" value={desde} onChange={(e) => setDesde(e.target.value)} />
        </label>
        <input className="buscador" type="search" aria-label="Buscar albaranes" placeholder="Buscar" value={busqueda} onChange={(e) => setBusqueda(e.target.value)} autoFocus />
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {albaranes === null && !error && <p className="muted">Cargando…</p>}
      {albaranes && visibles.length === 0 && (
        <p className="vacio-ficha">{busqueda ? "Ninguno coincide con la búsqueda." : "Todos los albaranes desde ese día tienen su carta de porte."}</p>
      )}
      {visibles.length > 0 && (
        <div className="tabla-desplazable">
          <table className="tabla-ficha tabla-elegir" aria-label="Albaranes sin carta de porte">
            <thead>
              <tr>
                <th>Albarán</th>
                <th>Fecha</th>
                <th>Cliente</th>
                <th>Destino</th>
                <th>Transportista</th>
                <th className="num">Líneas</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {visibles.map((a) => (
                <tr key={a.id}>
                  <td className="mono" data-titulo="Albarán">{a.numeroCompleto}</td>
                  <td data-titulo="Fecha">{fecha(a.fecha)}</td>
                  <td data-titulo="Cliente">{a.clienteNombre}</td>
                  <td data-titulo="Destino">{a.direccionEnvio ?? "—"}</td>
                  <td data-titulo="Transportista">{a.transportistaNombre ?? "—"}</td>
                  <td className="num" data-titulo="Líneas">{cantidad(a.lineas)}</td>
                  <td className="acciones-fila">
                    <button type="button" className="btn small" aria-label={`Hacer la carta del albarán ${a.numeroCompleto}`} onClick={() => onElegir(a)}>Hacer carta</button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </Modal>
  );
}
