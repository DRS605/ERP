import { Fragment } from "react";
import {
  claveDevolvible, cuanto, DESTINOS, devueltoDe, parteNueva, useLotesVendidos, useMotivosParaDevolver, valeLoDevuelto, type LineaDevolvible, type MotivoIncidencia, type ParteDevuelta,
} from "../lib/devolucionesVenta";
import { cantidad, fecha } from "../lib/format";
import { dineroEn } from "../lib/moneda";
import { redondear } from "../lib/redondeo";
import { Enlace } from "./Enlace";
import { Campo } from "./Ficha";

interface Props {
  /** Lo que se puede devolver y se está viendo. */
  devolvibles: LineaDevolvible[];
  partes: ParteDevuelta[];
  onCambio: (partes: ParteDevuelta[]) => void;
  motivos: MotivoIncidencia[];
  /** El de toda la devolución: dice adónde va lo que vuelve. */
  motivoId: string;
}

/** Lo que el cliente se llevó, por documentos: al escribir cuánto vuelve de una línea se dice de qué lote, adónde va y, si no es el de todo, por qué. */
export function LineasDevolucion({ devolvibles, partes, onCambio, motivos, motivoId }: Props) {
  const puestas = partes.filter((p) => cuanto(p) > 0);
  const lotes = useLotesVendidos(puestas.map((p) => p.origen));
  const elegibles = useMotivosParaDevolver(motivos, partes.map((p) => p.motivoId));
  const general = motivos.find((m) => m.id === motivoId);
  // Lo que ya vuelve se ve siempre, aunque se esté buscando otra cosa.
  const lineas = [...new Map([...devolvibles, ...partes.map((p) => p.origen)].map((l) => [claveDevolvible(l), l] as const)).values()];
  const actuales = new Map(devolvibles.map((l) => [claveDevolvible(l), l]));
  const documentos = [...new Map(lineas.map((l) => [l.numero, l])).values()];

  const cambiar = (origen: LineaDevolvible, clave: string | null, cambio: Partial<ParteDevuelta>) =>
    onCambio(clave ? partes.map((p) => (p.clave === clave ? { ...p, ...cambio } : p)) : [...partes, parteNueva(origen, cambio)]);
  const quitar = (clave: string) => onCambio(partes.filter((p) => p.clave !== clave));

  if (lineas.length === 0) return <p className="vacio-ficha">No queda nada que pueda devolver.</p>;
  return (
    <>
      <div className="tabla-desplazable">
        <table className="tabla-ficha tabla-lineas lineas-devolucion" aria-label="Lo que se puede devolver">
          <thead><tr><th>Artículo</th><th className="num">Se llevó</th><th className="num">Ya ha vuelto</th><th className="num">Precio</th><th className="num">Devuelve</th></tr></thead>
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
                {lineas.filter((l) => l.numero === d.numero).map((deAntes) => {
                  const clave = claveDevolvible(deAntes);
                  const l = actuales.get(clave) ?? deAntes;
                  const suyas = partes.filter((p) => claveDevolvible(p.origen) === clave);
                  const deMas = redondear(devueltoDe(partes, clave) - l.devolvible, 3);
                  const filas: (ParteDevuelta | null)[] = suyas.length > 0 ? suyas : [null];
                  return filas.map((p, i) => (
                    <Fragment key={`${clave}-${i}`}>
                      <tr>
                        {i === 0 ? (
                          <>
                            <td data-titulo="Artículo">
                              <div>
                                {l.descripcion}{l.referenciaCliente && <span className="dato-menor">Su ref. {l.referenciaCliente}</span>}
                                {l.facturas.length > 0 && l.albaranId && <span className="dato-menor">Facturado en <span className="mono">{l.facturas.join(", ")}</span></span>}
                                {l.porFacturar > 0 && l.albaranId && <span className="dato-menor">Sin facturar: {cantidad(l.porFacturar)}</span>}
                              </div>
                            </td>
                            <td data-titulo="Se llevó" className="num">{cantidad(l.entregada)}</td>
                            <td data-titulo="Ya ha vuelto" className="num">{l.devuelta ? cantidad(l.devuelta) : ""}</td>
                            <td data-titulo="Precio" className="num">
                              <div>{l.precioUnitario === null ? <span className="mal">Sin precio</span> : dineroEn(l.divisa).unitario(l.precioUnitario, 6)}{l.porcentajeDescuento > 0 && <span className="dato-menor">−{cantidad(l.porcentajeDescuento)} %</span>}</div>
                            </td>
                          </>
                        ) : <td colSpan={4} className="otra-parte">Otra parte de {l.descripcion}</td>}
                        <td data-titulo="Devuelve" className="num">
                          <input type="number" step="any" min={0} max={l.devolvible} className="num" aria-label={`Cuánto devuelve de ${l.descripcion}${i > 0 ? `, parte ${i + 1}` : ""}`} aria-invalid={deMas > 0 || undefined} disabled={l.devolvible <= 0}
                            value={p?.cantidad ?? ""} onChange={(e) => cambiar(l, p?.clave ?? null, { cantidad: e.target.value })} />
                          {i === 0 && deMas > 0 && <span className="dato-menor mal" role="alert">Solo puede devolver {cantidad(l.devolvible)}</span>}
                        </td>
                      </tr>
                      {p && (cuanto(p) > 0 || suyas.length > 1) && (
                        <tr className="notas-linea">
                          <td colSpan={5}>
                            <ComoVuelve parte={p} lotes={lotes[clave] ?? []} motivos={elegibles} general={general} varias={suyas.length > 1} ultima={i === suyas.length - 1} onCambio={(c) => cambiar(l, p.clave, c)} onQuitar={() => quitar(p.clave)}
                              onPartir={() => onCambio(partes.flatMap((x) => (x.clave === p.clave ? [x, parteNueva(l, { cantidad: "" })] : [x])))} />
                          </td>
                        </tr>
                      )}
                    </Fragment>
                  ));
                })}
              </Fragment>
            ))}
          </tbody>
        </table>
      </div>
      {puestas.length > 0 && <p className="nota-totales">Lo que vuelve valía <strong>{dineroEn(puestas[0].origen.divisa).dinero(valeLoDevuelto(puestas))}</strong> sin impuestos.</p>}
    </>
  );
}

/** De qué lote, adónde va y por qué vuelve una parte de una línea. */
function ComoVuelve({ parte: p, lotes, motivos, general, varias, ultima, onCambio, onPartir, onQuitar }: {
  parte: ParteDevuelta; lotes: { lote: string; cantidad: number }[]; motivos: MotivoIncidencia[]; general?: MotivoIncidencia; varias: boolean; ultima: boolean;
  onCambio: (cambio: Partial<ParteDevuelta>) => void; onPartir: () => void; onQuitar: () => void;
}) {
  const id = `dl_${p.clave}`;
  const motivo = motivos.find((m) => m.id === p.motivoId) ?? general;
  const suDestino = DESTINOS.find((d) => d.valor === motivo?.destino) ?? DESTINOS[0];
  const loteFuera = p.lote && !lotes.some((l) => l.lote === p.lote);
  return (
    <div className="rejilla como-vuelve">
      {(lotes.length > 1 || loteFuera) ? (
        <Campo etiqueta="Lote" id={`${id}_lote`} ancho={2}>
          <select id={`${id}_lote`} value={p.lote} onChange={(e) => onCambio({ lote: e.target.value })}>
            <option value="">El último que salió</option>
            {loteFuera && <option value={p.lote}>{p.lote}</option>}
            {lotes.map((l) => <option key={l.lote} value={l.lote}>{l.lote} · {cantidad(l.cantidad)}</option>)}
          </select>
        </Campo>
      ) : lotes.length === 1 && <div className="campo ancho-2 su-lote">Lote <span className="mono">{lotes[0].lote}</span></div>}
      <Campo etiqueta="Qué se hace con ello" id={`${id}_destino`} ancho={2}>
        <select id={`${id}_destino`} value={p.destino || suDestino.valor} onChange={(e) => onCambio({ destino: e.target.value as ParteDevuelta["destino"] })}>
          {DESTINOS.map((d) => <option key={d.valor} value={d.valor} title={d.detalle}>{d.nombre}</option>)}
        </select>
      </Campo>
      <Campo etiqueta="Motivo" id={`${id}_motivo`} ancho={2}>
        <select id={`${id}_motivo`} value={p.motivoId} onChange={(e) => onCambio({ motivoId: e.target.value })}>
          <option value="">{general?.nombre ?? "El de toda la devolución"}</option>
          {motivos.filter((m) => m.id !== general?.id).map((m) => <option key={m.id} value={m.id}>{m.nombre}</option>)}
        </select>
      </Campo>
      <div className="acciones-parte">
        {ultima && <button type="button" className="enlace" onClick={onPartir}>Otra parte va a otro sitio o es de otro lote</button>}
        {varias && <button type="button" className="enlace" onClick={onQuitar}>Quitar esta parte</button>}
      </div>
    </div>
  );
}
