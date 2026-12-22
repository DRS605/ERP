import { useState } from "react";
import { api } from "../lib/cliente";
import { fecha } from "../lib/format";
import { hoyIso } from "../lib/cartasPorte";
import { conUnidad, paraEscribir, type CaracteristicaArticulo } from "../lib/caracteristicas";
import type { EstadoCaracteristicas, FilaCaracteristica } from "../lib/caracteristicasArticulo";
import { CampoValor } from "./CampoValor";
import { Campo, SelectorMaestro } from "./Ficha";
import { Modal } from "./Modal";

interface Props {
  estado: EstadoCaracteristicas;
  /** El artículo; sin él, un alta. */
  articuloId?: string;
  soloLectura: boolean;
}

/** Pestaña «Características» del artículo: un campo por cada una, desde cuándo vale y su histórico. */
export function CaracteristicasArticulo({ estado, articuloId, soloLectura }: Props) {
  const [historico, setHistorico] = useState<FilaCaracteristica | null>(null);
  if (estado.cargando && !estado.error) return <p className="vacio-ficha">Cargando…</p>;
  const { filas, disponibles } = estado;
  const deVariante = filas.filter((f) => f.origen === "Variante");
  const deVariantes = filas.filter((f) => f.origen === "Plantilla");
  const editables = filas.filter((f) => f.origen === "Familia" || f.origen === "Articulo");

  return (
    <>
      {estado.error && <p className="ayuda-error" role="alert">{estado.error}</p>}
      {deVariante.length > 0 && (
        <p className="nota-campo">Esta variante se distingue por {deVariante.map((f) => `${f.caracteristica.nombre}: ${f.guardada?.texto ?? ""}`).join(", ")}.</p>
      )}
      {editables.length === 0 && <p className="vacio-ficha">Ni su familia lleva características ni tiene ninguna propia.</p>}
      <div className="rejilla">
        {editables.map((f) => {
          const c = f.caracteristica;
          const pasos = f.guardada?.historico ?? [];
          const proximo = [...pasos].reverse().find((h) => h.desde > hoyIso());
          return (
            <Campo key={c.id} etiqueta={conUnidad(c)} id={`ar_car_${c.id}`} obligatorio={f.obligatoria}>
              <CampoValor id={`ar_car_${c.id}`} caracteristica={c} valor={estado.valor(f)} onCambio={(v) => estado.cambiar(c.id, v)} />
              {!c.activa && <p className="nota-campo nota-heredada">De baja: no se ofrece en otros artículos</p>}
              {articuloId && pasos.length > 0 && (
                <p className="nota-campo nota-heredada">
                  {f.guardada?.desde && `Desde ${fecha(f.guardada.desde)} · `}
                  {proximo && `${proximo.texto ?? "Sin valor"} desde ${fecha(proximo.desde)} · `}
                  <button type="button" className="enlace" aria-label={`Histórico de ${c.nombre}`} onClick={() => setHistorico(f)}>Histórico</button>
                </p>
              )}
            </Campo>
          );
        })}
        {articuloId && !soloLectura && estado.hayCambios && (
          <>
            <h3 className="seccion-ficha">Cambio de valores</h3>
            <Campo etiqueta="Valen desde" id="ar_car_desde">
              <input id="ar_car_desde" type="date" value={estado.desde} onChange={(e) => estado.setDesde(e.target.value)} />
            </Campo>
            <p className="nota-campo nota-lado">Los anteriores quedan en el histórico.</p>
          </>
        )}
        {!soloLectura && disponibles.length > 0 && (
          <>
            <h3 className="seccion-ficha">Otras</h3>
            <Campo etiqueta="Añadir característica" id="ar_car_nueva" ancho={3}>
              <SelectorMaestro id="ar_car_nueva" valor="" opciones={disponibles.map((c) => ({ id: c.id, nombre: conUnidad(c) }))} onCambio={(v) => v && estado.anadir(v)} vacioTexto="Elige una" />
            </Campo>
          </>
        )}
      </div>
      {deVariantes.length > 0 && (
        <p className="nota-campo" style={{ marginTop: 14 }}>{deVariantes.map((f) => f.caracteristica.nombre).join(", ")}: {deVariantes.length === 1 ? "la tiene" : "las tiene"} cada variante.</p>
      )}
      {historico && articuloId && (
        <HistoricoCaracteristica fila={historico} articuloId={articuloId} soloLectura={soloLectura} onCerrar={() => setHistorico(null)}
          onGuardado={(lista) => {
            estado.actualizar(lista, historico.caracteristica.id);
            setHistorico(null);
          }} />
      )}
    </>
  );
}

/** El histórico de una característica: se corrige la fecha o el valor de cada paso, se añade o se quita. Se guarda aparte de la ficha. */
function HistoricoCaracteristica({ fila, articuloId, soloLectura, onCerrar, onGuardado }: {
  fila: FilaCaracteristica;
  articuloId: string;
  soloLectura: boolean;
  onCerrar: () => void;
  onGuardado: (lista: CaracteristicaArticulo[]) => void;
}) {
  const c = fila.caracteristica;
  const [pasos, setPasos] = useState(() => (fila.guardada?.historico ?? []).map((h, i) => ({ clave: i, desde: h.desde, valor: paraEscribir(c, h.valor) })));
  const cambiar = (clave: number, cambio: { desde?: string; valor?: string }) => setPasos((l) => l.map((p) => (p.clave === clave ? { ...p, ...cambio } : p)));

  async function guardar() {
    if (pasos.some((p) => !p.desde)) throw new Error("Indica desde qué día vale cada valor.");
    onGuardado(await api.put<CaracteristicaArticulo[]>(`/productos/${articuloId}/caracteristicas/${c.id}`, { valores: pasos.map((p) => ({ desde: p.desde, valor: p.valor.trim() || null })) }));
  }

  return (
    <Modal titulo={`${conUnidad(c)}: histórico`} onCerrar={onCerrar} onGuardar={soloLectura ? undefined : guardar}>
      <fieldset className="sin-marco" disabled={soloLectura}>
        {pasos.length === 0 ? <p className="vacio-ficha">Sin valores.</p> : (
          <table className="tabla-ficha" aria-label={`Histórico de ${c.nombre}`}>
            <thead><tr><th>Desde</th><th>Valor</th>{!soloLectura && <th aria-label="Acciones" />}</tr></thead>
            <tbody>
              {pasos.map((p, i) => (
                <tr key={p.clave}>
                  <td data-titulo="Desde"><input type="date" aria-label={`Desde ${i + 1}`} value={p.desde} onChange={(e) => cambiar(p.clave, { desde: e.target.value })} /></td>
                  <td data-titulo="Valor"><CampoValor etiqueta={`Valor ${i + 1}`} caracteristica={c} valor={p.valor} onCambio={(valor) => cambiar(p.clave, { valor })} /></td>
                  {!soloLectura && (
                    <td className="acciones-fila"><button type="button" className="btn small ghost" aria-label={`Quitar el valor ${i + 1}`} onClick={() => setPasos((l) => l.filter((x) => x.clave !== p.clave))}>Quitar</button></td>
                  )}
                </tr>
              ))}
            </tbody>
          </table>
        )}
        {!soloLectura && (
          <div className="pie-lista">
            <button type="button" className="btn small secondary" onClick={() => setPasos((l) => [{ clave: Math.max(-1, ...l.map((p) => p.clave)) + 1, desde: "", valor: "" }, ...l])}>+ Añadir valor</button>
          </div>
        )}
      </fieldset>
    </Modal>
  );
}
