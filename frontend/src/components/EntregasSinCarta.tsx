import { useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import type { EntregaSinCarta } from "../lib/cartasPorte";
import { cantidad, fecha } from "../lib/format";
import { haceUnMes } from "../lib/hoy";
import { MarcaFilas, marcarFilas } from "./MarcaFilas";
import { Modal } from "./Modal";

interface Props {
  titulo: string;
  /** Los que ya están en la carta que se está haciendo: no se ofrecen. */
  salvo?: string[];
  textoAceptar: string;
  onElegir: (entregas: EntregaSinCarta[]) => void;
  onCerrar: () => void;
}

const NOMBRE = { Albaran: "Albarán", Factura: "Factura" };
const SIN_TRANSPORTISTA = "\u0000";

/** Elige lo que va en una carta de porte, entre los albaranes que aún no la tienen y las facturas que han entregado mercancía sin albarán. */
export function EntregasSinCarta({ titulo, salvo = [], textoAceptar, onElegir, onCerrar }: Props) {
  const [desde, setDesde] = useState(haceUnMes);
  const [entregas, setEntregas] = useState<EntregaSinCarta[] | null>(null);
  const [error, setError] = useState("");
  const [busqueda, setBusqueda] = useState("");
  const [transportista, setTransportista] = useState("");
  const [elegidas, setElegidas] = useState<Set<string>>(new Set());

  useEffect(() => {
    if (!desde) return;
    let vigente = true;
    setError("");
    api.get<EntregaSinCarta[]>(`/cartas-porte/albaranes?desde=${desde}`)
      .then((r) => vigente && setEntregas(r ?? []))
      .catch((e: Error) => vigente && setError(e.message || "No se pudieron leer los albaranes."));
    return () => {
      vigente = false;
    };
  }, [desde]);

  const quedan = useMemo(() => (entregas ?? []).filter((e) => !salvo.includes(e.id)), [entregas, salvo]);
  const transportistas = useMemo(() => [...new Set(quedan.map((e) => e.transportistaNombre ?? SIN_TRANSPORTISTA))].sort((a, b) => a.localeCompare(b, "es")), [quedan]);
  const visibles = useMemo(() => {
    const q = busqueda.trim().toLowerCase();
    return quedan.filter((e) => (!transportista || (e.transportistaNombre ?? SIN_TRANSPORTISTA) === transportista)
      && (!q || [e.numeroCompleto, e.referencia, e.clienteNombre, e.direccionEnvio, e.transportistaNombre].some((v) => (v ?? "").toLowerCase().includes(q))));
  }, [quedan, busqueda, transportista]);
  // Lo marcado se queda aunque el filtro lo esconda; van en el orden en que se marcan.
  const marcadas = [...elegidas].map((id) => quedan.find((e) => e.id === id)).filter((e) => e !== undefined);
  const marcar = (claves: string[], marcado: boolean) => setElegidas((antes) => marcarFilas(antes, claves, marcado));

  function aceptar() {
    if (!marcadas.length) throw new Error("Marca al menos uno.");
    onElegir(marcadas);
  }

  return (
    <Modal titulo={titulo} onCerrar={onCerrar} ancho={920} onGuardar={aceptar} textoGuardar={marcadas.length > 1 ? `${textoAceptar} (${marcadas.length})` : textoAceptar}>
      <div className="filtros-dialogo">
        <label>
          <span>Desde</span>
          <input type="date" aria-label="Albaranes desde" value={desde} onChange={(e) => setDesde(e.target.value)} />
        </label>
        {transportistas.length > 1 && (
          <label>
            <span>Transportista</span>
            <select aria-label="Transportista de los albaranes" value={transportista} onChange={(e) => setTransportista(e.target.value)}>
              <option value="">Todos</option>
              {transportistas.map((t) => <option key={t} value={t}>{t === SIN_TRANSPORTISTA ? "Sin transportista" : t}</option>)}
            </select>
          </label>
        )}
        <input className="buscador" type="search" aria-label="Buscar albaranes" placeholder="Buscar" value={busqueda} onChange={(e) => setBusqueda(e.target.value)} autoFocus />
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {entregas === null && !error && <p className="muted">Cargando…</p>}
      {entregas && visibles.length === 0 && (
        <p className="vacio-ficha">{busqueda || transportista ? "Ninguno coincide con la búsqueda." : "Todos los albaranes desde ese día tienen su carta de porte."}</p>
      )}
      {visibles.length > 0 && (
        <div className="tabla-desplazable">
          <table className="tabla-ficha tabla-elegir" aria-label="Albaranes sin carta de porte">
            <thead>
              <tr>
                <th><MarcaFilas claves={visibles.map((e) => e.id)} elegidos={elegidas} onMarcar={marcar} etiqueta="Elegir todos" /></th>
                <th>Documento</th>
                <th>Fecha</th>
                <th>Cliente</th>
                <th>Destino</th>
                <th>Transportista</th>
                <th className="num">Líneas</th>
              </tr>
            </thead>
            <tbody>
              {visibles.map((e) => (
                <tr key={e.id} onClick={() => marcar([e.id], !elegidas.has(e.id))}>
                  <td><span onClick={(x) => x.stopPropagation()}><MarcaFilas claves={[e.id]} elegidos={elegidas} onMarcar={marcar} etiqueta={`Elegir ${NOMBRE[e.tipo].toLowerCase()} ${e.numeroCompleto}`} /></span></td>
                  <td data-titulo="Documento"><div>{NOMBRE[e.tipo]} <span className="mono entero">{e.numeroCompleto}</span>{e.referencia && <span className="dato-menor">Su ref. {e.referencia}</span>}</div></td>
                  <td data-titulo="Fecha">{fecha(e.fecha)}</td>
                  <td data-titulo="Cliente">{e.clienteNombre}</td>
                  <td data-titulo="Destino">{e.direccionEnvio ?? "—"}</td>
                  <td data-titulo="Transportista">{e.transportistaNombre ?? "—"}</td>
                  <td className="num" data-titulo="Líneas">{cantidad(e.lineas)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </Modal>
  );
}
