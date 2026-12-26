import { CLASES_EFECTO, efectoEscrito, numeroSiguiente, repartir, sumaDe, type ClaseEfecto, type EfectoEscrito } from "../lib/efectos";
import { masDias } from "../lib/hoy";
import { redondear } from "../lib/redondeo";

/** Los pagarés, los cheques o las letras que se registran, cada uno con su vencimiento y su importe. */
export function EfectosNuevos({ efectos, total, onCambio }: { efectos: EfectoEscrito[]; /** Lo que suman los vencimientos. */ total: number; onCambio: (e: EfectoEscrito[]) => void }) {
  const poner = (clave: number, cambio: Partial<EfectoEscrito>) => onCambio(efectos.map((e) => (e.clave === clave ? { ...e, ...cambio } : e)));
  const cual = (i: number) => (efectos.length > 1 ? ` del documento ${i + 1}` : "");
  function anadir() {
    const ultimo = efectos[efectos.length - 1];
    const falta = redondear(total - sumaDe(efectos));
    onCambio([...efectos, efectoEscrito({ clase: ultimo?.clase, numero: numeroSiguiente(ultimo?.numero ?? ""), vencimiento: ultimo?.vencimiento ? masDias(ultimo.vencimiento, 30) : "", importe: falta > 0 ? String(falta) : "" })]);
  }
  return (
    <>
      <div className="tabla-desplazable">
        <table className="tabla-ficha tabla-lineas" aria-label="Documentos de pago">
          <thead><tr><th>Documento</th><th>Número</th><th>Vencimiento</th><th className="num">Importe</th>{efectos.length > 1 && <th aria-label="Acciones" />}</tr></thead>
          <tbody>
            {efectos.map((e, i) => (
              <tr key={e.clave}>
                <td data-titulo="Documento">
                  <select aria-label={`Tipo${cual(i)}`} value={e.clase} onChange={(x) => poner(e.clave, { clase: x.target.value as ClaseEfecto })}>{CLASES_EFECTO.map((c) => <option key={c.valor} value={c.valor}>{c.nombre}</option>)}</select>
                </td>
                <td data-titulo="Número"><input className="mono" aria-label={`Número${cual(i)}`} maxLength={25} value={e.numero} onChange={(x) => poner(e.clave, { numero: x.target.value })} /></td>
                <td data-titulo="Vencimiento"><input type="date" aria-label={`Vencimiento${cual(i)}`} value={e.vencimiento} onChange={(x) => poner(e.clave, { vencimiento: x.target.value })} /></td>
                <td data-titulo="Importe" className="num"><input className="num" type="number" min="0" step="0.01" aria-label={`Importe${cual(i)}`} value={e.importe} onChange={(x) => poner(e.clave, { importe: x.target.value })} /></td>
                {efectos.length > 1 && <td className="acciones-fila"><button type="button" className="btn small ghost" aria-label={`Quitar el documento ${i + 1}`} onClick={() => onCambio(efectos.filter((x) => x !== e))}>✕</button></td>}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <p className="botones-lineas">
        <button type="button" className="btn small secondary" onClick={anadir}>+ Añadir documento</button>
        {efectos.length > 1 && total > 0 && <button type="button" className="btn small ghost" onClick={() => onCambio(repartir(total, efectos))}>Repartir a partes iguales</button>}
      </p>
    </>
  );
}
