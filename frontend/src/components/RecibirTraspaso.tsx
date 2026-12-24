import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { motivoVale, useMotivosAlmacen, type DocumentoAlmacen } from "../lib/documentosAlmacen";
import { hoyIso } from "../lib/hoy";
import { nombreUbicacion, ubicacionesDeEntrada, type Ubicacion } from "../lib/movimientosStock";
import { cuerpoRecepcion, faltaDe, hayBajas, recepcionDe, type LineaPorRecibir, type LoQueFalta } from "../lib/traspasos";
import { cantidadCon, unidadPara } from "../lib/unidades";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

interface Props {
  documento: DocumentoAlmacen;
  onRecibido: (documento: DocumentoAlmacen) => void;
  onCerrar: () => void;
}

/** Lo que llega de un traspaso: cuánto, dónde se deja y qué pasa con lo que falta. Se puede recibir en varias veces. */
export function RecibirTraspaso({ documento: d, onRecibido, onCerrar }: Props) {
  const [f, setF] = useState(() => recepcionDe(d));
  const [ubicaciones, setUbicaciones] = useState<Ubicacion[]>([]);
  const [motivos] = useMotivosAlmacen();
  useEffect(() => {
    let vigente = true;
    api.get<Ubicacion[]>(`/inventario/ubicaciones?almacenId=${d.almacenDestinoId}`).then((l) => vigente && setUbicaciones(Array.isArray(l) ? ubicacionesDeEntrada(l) : [])).catch(() => undefined);
    return () => {
      vigente = false;
    };
  }, [d.almacenDestinoId]);

  const poner = (cambio: Partial<typeof f>) => setF((x) => ({ ...x, ...cambio }));
  const cambiar = (id: string, cambio: Partial<LineaPorRecibir>) => setF((x) => ({ ...x, lineas: x.lineas.map((l) => (l.lineaId === id ? { ...l, ...cambio } : l)) }));
  const bajas = hayBajas(f);
  const deBaja = motivos.filter((m) => m.activo && motivoVale(m, "Salida"));
  const pideExplicacion = bajas && deBaja.find((m) => m.id === f.motivoId)?.pideExplicacion;
  const conFaltas = f.lineas.some((l) => (faltaDe(l) ?? 0) > 0);

  async function recibir() {
    onRecibido(await api.post<DocumentoAlmacen>(`/inventario/documentos/${d.id}/recibir`, cuerpoRecepcion(f, motivos)));
  }

  return (
    <Modal titulo={`Recibir ${d.numero} en ${d.almacenDestino}`} ancho={940} textoGuardar="Recibir" onCerrar={onCerrar} onGuardar={recibir}>
      <div className="tabla-desplazable">
        <table className="tabla-ficha tabla-lineas lineas-almacen" aria-label="Cantidades recibidas">
          <thead>
            <tr><th>Artículo</th><th className="num">Enviado</th><th className="num">Recibido</th>{ubicaciones.length > 0 && <th>Ubicación de destino</th>}{conFaltas && <th>Pendiente</th>}</tr>
          </thead>
          <tbody>
            {f.lineas.map((l, i) => {
              const falta = faltaDe(l);
              return (
                <tr key={l.lineaId}>
                  <td data-titulo="Artículo"><strong>{l.articulo}</strong><span className="dato-menor mono">{[l.codigo, l.lote && `lote ${l.lote}`].filter(Boolean).join(" · ")}</span></td>
                  <td data-titulo="Enviado" className="num">{cantidadCon(l.enCamino, l.unidad)}</td>
                  <td data-titulo="Recibido" className="num">
                    <span className="cantidad-unidad">
                      <input className="num" type="number" step="any" min="0" max={l.enCamino} aria-label={`Recibido, línea ${i + 1}`} aria-invalid={falta === null || undefined} value={l.llega}
                        onChange={(e) => cambiar(l.lineaId, { llega: e.target.value })} />
                      <span>{l.unidad && unidadPara(Number(l.llega) || 0, l.unidad)}</span>
                    </span>
                  </td>
                  {ubicaciones.length > 0 && (
                    <td data-titulo="Ubicación de destino">
                      <select aria-label={`Ubicación de destino, línea ${i + 1}`} value={l.ubicacionId} onChange={(e) => cambiar(l.lineaId, { ubicacionId: e.target.value })}>
                        <option value="">Según artículo</option>
                        {ubicaciones.map((u) => <option key={u.id} value={u.id}>{nombreUbicacion(u)}</option>)}
                      </select>
                    </td>
                  )}
                  {conFaltas && (
                    <td data-titulo="Pendiente">
                      {falta !== null && falta > 0 && (
                        <>
                          <select aria-label={`Pendiente, línea ${i + 1}`} value={l.falta} onChange={(e) => cambiar(l.lineaId, { falta: e.target.value as LoQueFalta })}>
                            <option value="SigueEnCamino">Pendiente de recibir</option>
                            <option value="SeDaDeBaja">Dar de baja</option>
                            <option value="VuelveAlOrigen">Vuelve a {d.almacen}</option>
                          </select>
                          <span className="dato-menor">{cantidadCon(falta, l.unidad)}</span>
                        </>
                      )}
                    </td>
                  )}
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      <div className="rejilla datos-recepcion">
        <Campo etiqueta="Fecha" id="rt_fecha"><input id="rt_fecha" type="date" min={d.fecha} max={hoyIso()} value={f.fecha} onChange={(e) => poner({ fecha: e.target.value })} /></Campo>
        <Campo etiqueta="Recibido por" id="rt_persona" ancho={bajas ? 2 : 4}><input id="rt_persona" maxLength={120} value={f.persona} onChange={(e) => poner({ persona: e.target.value })} /></Campo>
        {bajas && (
          <Campo etiqueta="Motivo de la baja" id="rt_motivo">
            <select id="rt_motivo" value={f.motivoId} onChange={(e) => poner({ motivoId: e.target.value })}>
              <option value="">Sin elegir</option>
              {deBaja.map((m) => <option key={m.id} value={m.id}>{m.nombre}</option>)}
            </select>
          </Campo>
        )}
        <Campo etiqueta="Observaciones" id="rt_obs" ancho={6} obligatorio={pideExplicacion}><textarea id="rt_obs" rows={2} maxLength={1000} value={f.observaciones} onChange={(e) => poner({ observaciones: e.target.value })} /></Campo>
      </div>
    </Modal>
  );
}
