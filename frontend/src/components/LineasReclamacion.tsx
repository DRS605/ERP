import { Fragment, useEffect, useMemo, useState } from "react";
import { claveDevolvible, useLotesVendidos, type FuenteDevolvible, type MotivoIncidencia } from "../lib/devolucionesVenta";
import { cantidad, fecha } from "../lib/format";
import { dineroEn } from "../lib/moneda";
import {
  cuantoReclama, importeDe, lineaReclamada, motivosParaReclamar, seReclama, totalReclamado, useReclamable, valeDe, type FormularioReclamacion, type LineaReclamable, type LineaReclamada, type LoReclamable,
} from "../lib/reclamacionesVenta";
import { DocumentosEnlazados, Enlace } from "./Enlace";
import { Campo } from "./Ficha";

interface Props {
  /** De qué se parte. */
  fuentes: FuenteDevolvible[];
  clienteId: string | null;
  form: FormularioReclamacion;
  poner: (cambio: Partial<FormularioReclamacion>) => void;
  motivos: MotivoIncidencia[];
  onLeido?: (leido: LoReclamable) => void;
  /** La que se está cambiando: no se cita a sí misma. */
  deId?: string;
}

/** Lo que el cliente se ha llevado, por documentos: se escribe cuánto de cada cosa reclama y, si no es todo lo que costó, por qué importe. */
export function LineasReclamacion({ fuentes, clienteId, form, poner, motivos, onLeido, deId }: Props) {
  const [todo, setTodo] = useState(false);
  const [texto, setTexto] = useState("");
  const deCliente = todo || fuentes.some((f) => f.que === "clienteId");
  const todas = useMemo<FuenteDevolvible[]>(() => [...fuentes, ...(todo && clienteId && !fuentes.some((f) => f.que === "clienteId") ? [{ que: "clienteId" as const, id: clienteId }] : [])], [fuentes, todo, clienteId]);
  const { leido, error } = useReclamable(todas, texto);
  useEffect(() => { if (leido) onLeido?.(leido); }, [leido, onLeido]);

  return (
    <>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {deCliente ? (
        <div className="acciones-lista filtros-lista">
          <input className="buscador" type="search" aria-label="Buscar en lo que se ha llevado" placeholder="Buscar" value={texto} onChange={(e) => setTexto(e.target.value)} />
        </div>
      ) : clienteId && <p><button type="button" className="btn small secondary" onClick={() => setTodo(true)}>Ver todo lo que se ha llevado</button></p>}
      {leido?.hayMas && <p className="aviso" role="note">Se ha llevado más cosas de las que caben: busca el artículo o el número del documento.</p>}
      {todas.length > 0 && !leido && !error ? <p className="muted">Cargando…</p>
        : <Lineas reclamables={(leido?.lineas ?? []).map((l) => ({ ...l, reclamaciones: l.reclamaciones.filter((x) => x.id !== deId) }))} lineas={form.lineas} onCambio={(lineas) => poner({ lineas })} motivos={motivos} motivoId={form.motivoId} vacio={todas.length > 0} />}
    </>
  );
}

function Lineas({ reclamables, lineas: escritas, onCambio, motivos, motivoId, vacio }: { reclamables: LineaReclamable[]; lineas: LineaReclamada[]; onCambio: (lineas: LineaReclamada[]) => void; motivos: MotivoIncidencia[]; motivoId: string; vacio: boolean }) {
  const puestas = seReclama({ lineas: escritas });
  const lotes = useLotesVendidos(puestas.map((l) => l.origen));
  const elegibles = motivosParaReclamar(motivos, escritas.map((l) => l.motivoId));
  const general = motivos.find((m) => m.id === motivoId);
  // Lo que ya se reclama se ve siempre, aunque se esté buscando otra cosa.
  const deTodo = [...new Map([...escritas.map((l) => l.origen), ...reclamables].map((l) => [claveDevolvible(l), l] as const)).values()];
  const documentos = [...new Map(deTodo.map((l) => [l.numero, l])).values()];
  const cambiar = (origen: LineaReclamable, cambio: Partial<LineaReclamada>) => {
    const clave = claveDevolvible(origen);
    onCambio(escritas.some((l) => claveDevolvible(l.origen) === clave) ? escritas.map((l) => (claveDevolvible(l.origen) === clave ? { ...l, ...cambio } : l)) : [...escritas, lineaReclamada(origen, cambio)]);
  };

  if (deTodo.length === 0) return vacio ? <p className="vacio-ficha">No se ha llevado nada que coincida.</p> : null;
  return (
    <>
      <div className="tabla-desplazable">
        <table className="tabla-ficha tabla-lineas lineas-devolucion" aria-label="Lo que puede reclamar">
          <thead><tr><th>Artículo</th><th className="num">Se llevó</th><th className="num">Le costó</th><th className="num">Reclama</th><th className="num">Por importe de</th></tr></thead>
          <tbody>
            {documentos.map((d) => (
              <Fragment key={d.numero}>
                <tr className="grupo-documento">
                  <th colSpan={5} scope="rowgroup">
                    {d.albaranId ? "Albarán" : d.esTicket ? "Ticket" : "Factura"} <Enlace a={d.albaranId ? `/albaranes/${d.albaranId}` : `/facturas/${d.facturaId}`} className="mono entero">{d.numero}</Enlace>
                    <span className="dato">{fecha(d.fecha)}</span>
                    {d.facturarANombre && <span className="dato">Se factura a {d.facturarANombre}</span>}
                  </th>
                </tr>
                {deTodo.filter((l) => l.numero === d.numero).map((l) => {
                  const clave = claveDevolvible(l);
                  const suya = escritas.find((x) => claveDevolvible(x.origen) === clave);
                  const cuanto = suya ? cuantoReclama(suya) : 0;
                  const { dinero } = dineroEn(l.divisa);
                  return (
                    <Fragment key={clave}>
                      <tr>
                        <td data-titulo="Artículo">
                          <div>
                            {l.descripcion}{l.referenciaCliente && <span className="dato-menor">Su ref. {l.referenciaCliente}</span>}
                            {l.facturas.length > 0 && l.albaranId && <span className="dato-menor">Facturado en <span className="mono">{l.facturas.join(", ")}</span></span>}
                            {l.reclamaciones.length > 0 && <span className="dato-menor">Ya reclamado en <DocumentosEnlazados documentos={l.reclamaciones} base="/reclamaciones" /></span>}
                          </div>
                        </td>
                        <td data-titulo="Se llevó" className="num">{cantidad(l.cantidad)}</td>
                        <td data-titulo="Le costó" className="num">{l.precioUnitario === null ? <span className="mal">Sin precio</span> : dinero(l.base)}</td>
                        <td data-titulo="Reclama" className="num">
                          <input type="number" step="any" min={0} max={l.cantidad} className="num" aria-label={`Cuánto reclama de ${l.descripcion}`} aria-invalid={cuanto > l.cantidad || undefined}
                            value={suya?.cantidad ?? ""} onChange={(e) => cambiar(l, { cantidad: e.target.value })} />
                          {cuanto > l.cantidad && <span className="dato-menor mal" role="alert">Solo se llevó {cantidad(l.cantidad)}</span>}
                        </td>
                        <td data-titulo="Por importe de" className="num">
                          {suya && cuanto > 0 && l.precioUnitario !== null && (
                            <>
                              <input type="number" step="0.01" min={0} max={l.base} className="num" aria-label={`Por qué importe reclama ${l.descripcion}`} aria-invalid={importeDe(suya) > l.base || undefined}
                                value={suya.importe ?? String(valeDe(l, cuanto))} onChange={(e) => cambiar(l, { importe: e.target.value })} onBlur={(e) => { if (!e.target.value) cambiar(l, { importe: null }); }} />
                              {importeDe(suya) > l.base && <span className="dato-menor mal" role="alert">Le costó {dinero(l.base)}</span>}
                            </>
                          )}
                        </td>
                      </tr>
                      {suya && cuanto > 0 && (
                        <tr className="notas-linea">
                          <td colSpan={5}>
                            <div className="rejilla como-vuelve">
                              {l.mercancia && (
                                <Campo etiqueta="Lote" id={`rl_${clave}_lote`} ancho={2}>
                                  <input id={`rl_${clave}_lote`} className="mono" maxLength={80} list={`rl_${clave}_lotes`} value={suya.lote} onChange={(e) => cambiar(l, { lote: e.target.value })} />
                                  <datalist id={`rl_${clave}_lotes`}>{(lotes[clave] ?? []).map((x) => <option key={x.lote} value={x.lote}>{cantidad(x.cantidad)}</option>)}</datalist>
                                </Campo>
                              )}
                              <Campo etiqueta="Motivo" id={`rl_${clave}_motivo`} ancho={2}>
                                <select id={`rl_${clave}_motivo`} value={suya.motivoId} onChange={(e) => cambiar(l, { motivoId: e.target.value })}>
                                  <option value="">{general?.nombre ?? "El de toda la reclamación"}</option>
                                  {elegibles.filter((m) => m.id !== general?.id).map((m) => <option key={m.id} value={m.id}>{m.nombre}</option>)}
                                </select>
                              </Campo>
                            </div>
                          </td>
                        </tr>
                      )}
                    </Fragment>
                  );
                })}
              </Fragment>
            ))}
          </tbody>
        </table>
      </div>
      {puestas.length > 0 && <p className="nota-totales">Reclama <strong>{dineroEn(puestas[0].origen.divisa).dinero(totalReclamado(puestas))}</strong> sin impuestos.</p>}
    </>
  );
}
