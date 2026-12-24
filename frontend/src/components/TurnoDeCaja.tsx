import type { ReactNode } from "react";
import { nombreMotivo, nombrePieza, textoDiferencia, type TurnoCaja } from "../lib/cajas";
import { eur, fechaHora, tantoPorCiento } from "../lib/format";
import { EFECTIVO } from "../lib/mostrador";
import { redondear } from "../lib/redondeo";

const hora = (instante: string) => fechaHora(instante).slice(-5);
const conSigno = (n: number) => (n > 0 ? `+${eur(n)}` : eur(n));

/** Lo que debería haber de cada forma de pago y, si ya se ha contado, lo que había. */
export function Arqueo({ turno: t }: { turno: TurnoCaja }) {
  const contado = t.cerradoEn !== null;
  const total = (de: (f: TurnoCaja["formas"][number]) => number | null) => redondear(t.formas.reduce((s, f) => s + (de(f) ?? 0), 0));
  return (
    <table className="tabla-ficha" aria-label="Arqueo">
      <thead><tr><th>Forma de pago</th>{!t.aCiegas && <th className="num">{contado ? "Debía haber" : "Tiene que haber"}</th>}{contado && <><th className="num">Contado</th><th className="num">Diferencia</th></>}</tr></thead>
      <tbody>
        {t.formas.map((f) => (
          <tr key={f.metodo}>
            <td>{f.metodo}{f.operaciones > 0 && <span className="dato-menor">{f.operaciones === 1 ? "1 cobro" : `${f.operaciones} cobros`}</span>}</td>
            {!t.aCiegas && <td className="num" data-titulo={contado ? "Debía haber" : "Tiene que haber"}>{eur(f.esperado ?? 0)}</td>}
            {contado && <><td className="num" data-titulo="Contado">{eur(f.contado ?? 0)}</td><td data-titulo="Diferencia" className={`num${f.diferencia ? " mal" : ""}`}>{f.diferencia ? conSigno(f.diferencia) : ""}</td></>}
          </tr>
        ))}
        {contado && t.formas.length > 1 && (
          <tr><td><strong>Total</strong></td><td className="num" data-titulo="Debía haber"><strong>{eur(total((f) => f.esperado))}</strong></td><td className="num" data-titulo="Contado"><strong>{eur(total((f) => f.contado))}</strong></td><td data-titulo="Diferencia" className={`num${t.diferencia ? " mal" : ""}`}><strong>{t.diferencia ? conSigno(t.diferencia) : ""}</strong></td></tr>
        )}
      </tbody>
    </table>
  );
}

/** El dinero del cajón: con lo que se abrió, lo que ha entrado y salido, y cómo quedó. */
export function Cajon({ turno: t, onQuitar }: { turno: TurnoCaja; onQuitar?: (id: string) => void }) {
  const efectivo = t.formas.find((f) => f.metodo === EFECTIVO);
  const conQuitar = onQuitar !== undefined && t.apuntes.length > 0;
  const fila = (clave: string, que: ReactNode, importe: number, quitar?: ReactNode, fuerte?: boolean) => (
    <tr key={clave}><td>{fuerte ? <strong>{que}</strong> : que}</td><td className="num">{fuerte ? <strong>{eur(importe)}</strong> : eur(importe)}</td>{conQuitar && <td className="acciones-fila">{quitar}</td>}</tr>
  );
  return (
    <table className="tabla-ficha tabla-cifras" aria-label="Cajón">
      <tbody>
        {fila("fondo", <>Al abrir{t.diferenciaAlAbrir !== 0 && <span className="dato-menor mal">{textoDiferencia(t.diferenciaAlAbrir, eur)} de los {eur(t.fondoAnterior ?? 0)} que se dejaron</span>}</>, t.fondo)}
        {efectivo?.cobrado != null && efectivo.operaciones > 0 && fila("cobrado", "Cobrado en efectivo", efectivo.cobrado)}
        {t.apuntes.map((a) => fila(a.id,
          <>{nombreMotivo(a.tipo, a.motivo)}{a.concepto && `: ${a.concepto}`}<span className="dato-menor">{hora(a.en)} · {a.quien}</span></>,
          a.tipo === "Entrada" ? a.importe : -a.importe,
          <button type="button" className="btn small terciario peligro" aria-label={`Quitar ${nombreMotivo(a.tipo, a.motivo)} de ${eur(a.importe)}`} onClick={() => onQuitar?.(a.id)}>Quitar</button>))}
        {efectivo?.esperado != null && fila("esperado", t.cerradoEn ? "Debía haber" : "Tiene que haber", efectivo.esperado, null, true)}
        {t.cerradoEn && efectivo && (
          <>
            {fila("contado", "Había", efectivo.contado ?? 0, null, true)}
            {t.retirado > 0 && fila("retirado", "Se llevó quien la cerró", -t.retirado)}
            {fila("queda", "Se dejó en el cajón", t.fondoFinal)}
          </>
        )}
      </tbody>
    </table>
  );
}

/** Con qué billetes y monedas se contó. */
export function Desglose({ turno: t }: { turno: TurnoCaja }) {
  if (t.desglose.length === 0) return null;
  return (
    <>
      <h3 className="seccion-ficha">Billetes y monedas</h3>
      <ul className="desglose-caja">{t.desglose.map((p) => <li key={p.valor}><strong>{p.cuantas}</strong> de {nombrePieza(p.valor)}</li>)}</ul>
    </>
  );
}

/** Lo que se ha vendido mientras ha estado abierta. */
export function VentasDeCaja({ turno: t }: { turno: TurnoCaja }) {
  if (!t.ventas) return <p className="vacio-ficha">Se ven cuando se cierre la caja.</p>;
  const { tickets, facturas, anuladas, pendiente, impuestos, personas } = t.ventas;
  if (tickets.cuantas + facturas.cuantas + anuladas.length === 0) return <p className="vacio-ficha">No se ha vendido nada.</p>;
  const conRecargo = impuestos.some((i) => i.cuotaRecargo !== 0);
  const cuantos = [{ que: tickets.cuantas === 1 ? "ticket" : "tickets", grupo: tickets }, { que: facturas.cuantas === 1 ? "factura" : "facturas", grupo: facturas }].filter((x) => x.grupo.cuantas > 0);
  return (
    <>
      <table className="tabla-ficha tabla-cifras" aria-label="Lo vendido">
        <tbody>
          {cuantos.map(({ que, grupo }) => (
            <tr key={que}><td>{grupo.cuantas} {que}<span className="dato-menor mono">{grupo.primera === grupo.ultima ? grupo.primera : `${grupo.primera} a ${grupo.ultima}`}</span></td><td className="num">{eur(grupo.total)}</td></tr>
          ))}
          {cuantos.length > 1 && <tr><td><strong>Total</strong></td><td className="num"><strong>{eur(tickets.total + facturas.total)}</strong></td></tr>}
          {pendiente > 0 && <tr><td>Quedó a deber</td><td className="num">{eur(pendiente)}</td></tr>}
        </tbody>
      </table>
      {anuladas.length > 0 && <p>{anuladas.length === 1 ? "Anulado: " : "Anulados: "}<span className="mono">{anuladas.join(", ")}</span></p>}
      {impuestos.length > 0 && (
        <>
          <h3 className="seccion-ficha">Impuestos</h3>
          <table className="tabla-ficha" aria-label="Impuestos">
            <thead><tr><th>Tipo</th><th className="num">Base</th><th className="num">Cuota</th>{conRecargo && <th className="num">Recargo</th>}</tr></thead>
            <tbody>
              {impuestos.map((i) => (
                <tr key={`${i.esIgic}${i.porcentajeIva}${i.porcentajeRecargo}`}><td>{i.esIgic ? "IGIC" : "IVA"} {tantoPorCiento(i.porcentajeIva)}</td><td className="num">{eur(i.base)}</td><td className="num">{eur(i.cuotaIva)}</td>{conRecargo && <td className="num">{eur(i.cuotaRecargo)}</td>}</tr>
              ))}
            </tbody>
          </table>
        </>
      )}
      {personas.length > 1 && (
        <>
          <h3 className="seccion-ficha">Quién ha vendido</h3>
          <table className="tabla-ficha" aria-label="Quién ha vendido">
            <tbody>{personas.map((p) => <tr key={p.nombre ?? ""}><td>{p.nombre ?? "Sin saber quién"}<span className="dato-menor">{p.cuantas === 1 ? "1 venta" : `${p.cuantas} ventas`}</span></td><td className="num">{eur(p.total)}</td></tr>)}</tbody>
          </table>
        </>
      )}
    </>
  );
}
