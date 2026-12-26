import { useEffect, useMemo, useState } from "react";
import {
  desgloseDe, motivosDe, nombrePieza, pideConcepto, PIEZAS, sumaPiezas, textoDiferencia, type Caja, type Contadas, type MotivoApunte, type TipoApunte, type TurnoCaja,
} from "../lib/cajas";
import { api } from "../lib/cliente";
import { eur, fechaHora } from "../lib/format";
import { imprimirRollo } from "../lib/imprimirRollo";
import { EFECTIVO } from "../lib/mostrador";
import { redondear } from "../lib/redondeo";
import { useToast } from "../lib/toast";
import { useCuentasPropias } from "./CobroDeFactura";
import { Enlace } from "./Enlace";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

const numero = (texto: string) => (texto.trim() === "" ? NaN : Number(texto));
const vale = (n: number) => Number.isFinite(n) && n >= 0;

/** Cuántos hay de cada billete y de cada moneda. */
function PorPiezas({ contadas, onCambio }: { contadas: Contadas; onCambio: (contadas: Contadas) => void }) {
  return (
    <div className="piezas-caja" role="group" aria-label="Billetes y monedas">
      {PIEZAS.map((p, i) => (
        <label key={p}>
          <span>{nombrePieza(p)}</span>
          <input type="number" min="0" step="1" inputMode="numeric" autoFocus={i === 0} aria-label={`Cantidad de ${nombrePieza(p)}`} value={contadas[p] ?? ""} onChange={(e) => onCambio({ ...contadas, [p]: e.target.value })} />
        </label>
      ))}
    </div>
  );
}

/** El efectivo que hay: por billetes y monedas, o el total de una vez. */
function Efectivo({ id, etiqueta, contadas, onContadas, total, onTotal }: { id: string; etiqueta: string; contadas: Contadas | null; onContadas: (c: Contadas | null) => void; total: string; onTotal: (t: string) => void }) {
  return (
    <>
      <div className="efectivo-caja">
        <Campo etiqueta={etiqueta} id={id} ancho={2}>
          <input id={id} type="number" step="0.01" min="0" autoFocus={!contadas} readOnly={!!contadas} value={contadas ? String(sumaPiezas(contadas)) : total} onChange={(e) => onTotal(e.target.value)} />
        </Campo>
        <button type="button" className="btn small secondary" onClick={() => { if (contadas) onTotal(sumaPiezas(contadas) ? String(sumaPiezas(contadas)) : total); onContadas(contadas ? null : {}); }}>
          {contadas ? "Indicar el total" : "Desglose de billetes y monedas"}
        </button>
      </div>
      {contadas && <PorPiezas contadas={contadas} onCambio={onContadas} />}
    </>
  );
}

/** Abre una caja con el dinero que hay en el cajón. */
export function AbrirCaja({ caja, onHecho, onCerrar }: { caja: Caja; onHecho: (caja: Caja) => void; onCerrar: () => void }) {
  const [contadas, setContadas] = useState<Contadas | null>(null);
  const [total, setTotal] = useState(String(caja.fondoPropuesto));
  const [nota, setNota] = useState("");
  const fondo = contadas ? sumaPiezas(contadas) : numero(total);
  const diferencia = caja.cierres > 0 && vale(fondo) ? redondear(fondo - caja.fondoPropuesto) : 0;
  return (
    <Modal conEscape titulo={`Abrir la caja «${caja.nombre}»`} ancho={560} textoGuardar="Abrir la caja" onCerrar={onCerrar} onGuardar={async () => {
      if (!vale(fondo)) throw new Error("Indica el efectivo contado.");
      onHecho(await api.post<Caja>(`/cajas/${caja.id}/abrir`, { fondo, nota: nota.trim() || null }));
    }}>
      <Efectivo id="ca_fondo" etiqueta="Efectivo contado (€)" contadas={contadas} onContadas={setContadas} total={total} onTotal={setTotal} />
      {caja.cierres > 0 && caja.ultimoCierre && <p className="nota-campo" role="note">Último cierre: {fechaHora(caja.ultimoCierre)}, con {eur(caja.fondoPropuesto)} en caja.</p>}
      {diferencia !== 0 && <p className="mal" role="status">{textoDiferencia(diferencia, eur)}. Se registra en el cierre.</p>}
      <div className="rejilla"><Campo etiqueta="Nota" id="ca_nota" ancho={6}><input id="ca_nota" maxLength={1000} value={nota} onChange={(e) => setNota(e.target.value)} /></Campo></div>
    </Modal>
  );
}

/** Dinero que se mete en el cajón, o que se saca de él, sin ser de una venta. */
export function ApunteDeCaja({ cajaId, tipo: suyo = "Salida", onHecho, onCerrar }: { cajaId: string; tipo?: TipoApunte; onHecho: (turno: TurnoCaja) => void; onCerrar: () => void }) {
  const [tipo, setTipo] = useState<TipoApunte>(suyo);
  const [motivo, setMotivo] = useState<MotivoApunte>(motivosDe(suyo)[0].valor);
  const [importe, setImporte] = useState("");
  const [concepto, setConcepto] = useState("");
  const cuentas = useCuentasPropias(true);
  const [cuentaId, setCuentaId] = useState("");
  const cuenta = cuentaId || cuentas.find((c) => c.predeterminada)?.id || cuentas[0]?.id || "";
  const conBanco = motivo === "Banco" && cuentas.length > 0;
  const cambiar = (t: TipoApunte) => { setTipo(t); if (!motivosDe(t).some((m) => m.valor === motivo)) setMotivo(motivosDe(t)[0].valor); };
  return (
    <Modal conEscape titulo="Entrada o salida de dinero" textoGuardar={tipo === "Entrada" ? "Registrar entrada" : "Registrar salida"} onCerrar={onCerrar} onGuardar={async () => {
      if (!(numero(importe) > 0)) throw new Error("Indica el importe.");
      if (pideConcepto(motivo) && !concepto.trim()) throw new Error(motivo === "Compra" ? "Indica el concepto de la compra." : motivo === "Anticipo" ? "Indica el destinatario." : "Indica el destino.");
      onHecho(await api.post<TurnoCaja>(`/cajas/${cajaId}/turno/apuntes`, { tipo, motivo, importe: numero(importe), concepto: concepto.trim() || null, ...(conBanco && { cuentaBancariaId: cuenta }) }));
    }}>
      <div className="segmentado separado" role="group" aria-label="Entrada o salida">
        {(["Salida", "Entrada"] as const).map((t) => <button key={t} type="button" className={tipo === t ? "activo" : ""} aria-pressed={tipo === t} onClick={() => cambiar(t)}>{t === "Salida" ? "Salida de caja" : "Entrada en caja"}</button>)}
      </div>
      <div className="rejilla">
        <Campo etiqueta="Importe (€)" id="cp_importe" ancho={2}><input id="cp_importe" type="number" step="0.01" min="0" autoFocus value={importe} onChange={(e) => setImporte(e.target.value)} /></Campo>
        <Campo etiqueta="Motivo" id="cp_motivo" ancho={4}>
          <select id="cp_motivo" value={motivo} onChange={(e) => setMotivo(e.target.value as MotivoApunte)}>{motivosDe(tipo).map((m) => <option key={m.valor} value={m.valor}>{m.nombre}</option>)}</select>
        </Campo>
        {conBanco && <Campo etiqueta="Cuenta bancaria" id="cp_cuenta" ancho={6}><select id="cp_cuenta" value={cuenta} onChange={(e) => setCuentaId(e.target.value)}>{cuentas.map((c) => <option key={c.id} value={c.id}>{c.alias}</option>)}</select></Campo>}
        <Campo etiqueta={motivo === "Compra" ? "Concepto" : motivo === "Anticipo" ? "Destinatario" : "Concepto"} id="cp_concepto" ancho={6}><input id="cp_concepto" maxLength={200} value={concepto} onChange={(e) => setConcepto(e.target.value)} /></Campo>
      </div>
      {motivo === "Compra" && <p className="nota-campo" role="note">Con factura, regístrala en Facturas de compra y págala desde esta caja para deducir el IVA.</p>}
    </Modal>
  );
}

/** Corrige lo que se dijo que había al abrirla. */
export function CorregirFondo({ turno, onHecho, onCerrar }: { turno: TurnoCaja; onHecho: (turno: TurnoCaja) => void; onCerrar: () => void }) {
  const [fondo, setFondo] = useState(String(turno.fondo));
  return (
    <Modal conEscape titulo="Corregir fondo de apertura" onCerrar={onCerrar} onGuardar={async () => {
      if (!vale(numero(fondo))) throw new Error("Indica el efectivo.");
      onHecho(await api.put<TurnoCaja>(`/cajas/${turno.cajaId}/turno/fondo`, { fondo: numero(fondo) }));
    }}>
      <div className="rejilla"><Campo etiqueta="Efectivo inicial (€)" id="cf_fondo" ancho={3}><input id="cf_fondo" type="number" step="0.01" min="0" autoFocus value={fondo} onChange={(e) => setFondo(e.target.value)} /></Campo></div>
      <p className="nota-campo" role="note">Se registran el usuario y el importe anterior.</p>
    </Modal>
  );
}

/** Cierra la caja: se cuenta lo que hay, se compara con lo que debería haber y se dice lo que se deja para la próxima vez. */
export function CerrarCaja({ caja, onHecho, onCerrar }: { caja: Pick<Caja, "id" | "nombre">; onHecho: (turno: TurnoCaja) => void; onCerrar: () => void }) {
  const toast = useToast();
  const [turno, setTurno] = useState<TurnoCaja | null>(null);
  const [error, setError] = useState("");
  const [contadas, setContadas] = useState<Contadas | null>({});
  const [total, setTotal] = useState("");
  const [otros, setOtros] = useState<Record<string, string>>({});
  // Null: lo de siempre, o todo lo que haya si no llega.
  const [queda, setQueda] = useState<string | null>(null);
  const [nota, setNota] = useState("");
  const [cerrado, setCerrado] = useState<TurnoCaja | null>(null);
  useEffect(() => {
    let vigente = true;
    api.get<TurnoCaja>(`/cajas/${caja.id}/turno`).then((t) => { if (vigente) { setTurno(t); setNota(t.nota ?? ""); } }).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [caja.id]);

  const efectivo = contadas ? sumaPiezas(contadas) : numero(total);
  const conEfectivo = contadas ? Object.values(contadas).some((v) => v.trim() !== "") : total.trim() !== "";
  const deEfectivo = turno?.formas.find((f) => f.metodo === EFECTIVO);
  const deOtros = useMemo(() => (turno?.formas ?? []).filter((f) => f.metodo !== EFECTIVO), [turno]);
  const habitual = turno?.fondoHabitual ?? 0;
  const propuesto = Number.isFinite(efectivo) ? Math.min(habitual, efectivo) : habitual;
  const fondoFinal = queda === null ? propuesto : numero(queda);
  const retirado = Number.isFinite(efectivo) && Number.isFinite(fondoFinal) ? redondear(efectivo - fondoFinal) : 0;
  // La diferencia no se dice hasta que se ha contado algo: si no, faltaría todo.
  const diferencia = (contado: number, esperado: number | null | undefined, escrito: boolean) => (esperado == null || !escrito || !Number.isFinite(contado) ? null : redondear(contado - esperado));
  const queDiferencia = (d: number | null) => d !== null && <span className={d === 0 ? "bien" : "mal"} role="status">{textoDiferencia(d, eur)}</span>;

  async function cerrar() {
    if (!turno) throw new Error("Importe cobrado sin determinar.");
    if (!conEfectivo || !vale(efectivo)) throw new Error("Indica el efectivo contado. Si no hay, 0.");
    const sinContar = deOtros.find((f) => f.esperado !== 0 && !Number.isFinite(numero(otros[f.metodo] ?? "")));
    if (sinContar) throw new Error(`Indica el importe de ${sinContar.metodo.toLowerCase()}.`);
    if (!vale(fondoFinal) || retirado < 0) throw new Error("El importe supera el efectivo en caja.");
    const desglose = contadas ? desgloseDe(contadas) : [];
    setCerrado(await api.post<TurnoCaja>(`/cajas/${caja.id}/cerrar`, {
      contado: [{ metodo: EFECTIVO, importe: efectivo }, ...deOtros.map((f) => ({ metodo: f.metodo, importe: numero(otros[f.metodo] ?? "") || 0 }))], fondoFinal, desglose: desglose.length > 0 ? desglose : null, nota: nota.trim() || null,
    }));
  }

  if (cerrado) {
    const terminar = () => onHecho(cerrado);
    return (
      <Modal conEscape titulo={`Caja «${caja.nombre}» cerrada`} onCerrar={terminar}>
        <p className={`resultado-caja ${cerrado.diferencia ? "mal" : "bien"}`} role="status">{textoDiferencia(cerrado.diferencia ?? 0, eur)}</p>
        <table className="tabla-ficha" aria-label="Resultado">
          <thead><tr><th>Forma de pago</th><th className="num">Efectivo teórico</th><th className="num">Contado</th></tr></thead>
          <tbody>{cerrado.formas.map((f) => <tr key={f.metodo}><td>{f.metodo}</td><td className="num">{eur(f.esperado ?? 0)}</td><td className="num">{eur(f.contado ?? 0)}</td></tr>)}</tbody>
        </table>
        <p>{cerrado.retirado > 0 && <>Retirada <strong>{eur(cerrado.retirado)}</strong>. </>}Efectivo en caja: <strong>{eur(cerrado.fondoFinal)}</strong>.</p>
        <div className="pie-modal pie-caja">
          <button type="button" className="btn small secondary" onClick={() => void imprimirRollo(cerrado.id, "cierre").catch((e: Error) => toast(e.message, "err"))}>Imprimir</button>
          <Enlace a={`/cierres-caja/${cerrado.id}`} className="btn small secondary">Ver el cierre</Enlace>
          <button type="button" className="btn small" autoFocus onClick={terminar}>Aceptar</button>
        </div>
      </Modal>
    );
  }

  return (
    <Modal conEscape titulo={`Cerrar la caja «${caja.nombre}»`} ancho={620} textoGuardar="Cerrar la caja" onCerrar={onCerrar} onGuardar={cerrar}>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {!turno && !error && <p className="muted">Cargando…</p>}
      {turno && (
        <>
          {turno.aCiegas && <p className="nota-campo" role="note">Indica el efectivo contado. El teórico se muestra al cerrar.</p>}
          <Efectivo id="cc_efectivo" etiqueta="Efectivo (€)" contadas={contadas} onContadas={setContadas} total={total} onTotal={setTotal} />
          {deEfectivo?.esperado != null && <p className="esperado-caja">Efectivo teórico {eur(deEfectivo.esperado)} {queDiferencia(diferencia(efectivo, deEfectivo.esperado, conEfectivo))}</p>}
          {deOtros.map((f) => (
            <div key={f.metodo} className="efectivo-caja">
              <Campo etiqueta={`${f.metodo} (€)`} id={`cc_${f.metodo}`} ancho={2}><input id={`cc_${f.metodo}`} type="number" step="0.01" value={otros[f.metodo] ?? ""} onChange={(e) => setOtros((o) => ({ ...o, [f.metodo]: e.target.value }))} /></Campo>
              {f.esperado !== null
                ? <>
                  <button type="button" className="btn small secondary" onClick={() => setOtros((o) => ({ ...o, [f.metodo]: String(f.esperado) }))}>Coincide con {eur(f.esperado)}</button>
                  {queDiferencia(diferencia(numero(otros[f.metodo] ?? ""), f.esperado, (otros[f.metodo] ?? "") !== ""))}
                </>
                : <span className="dato-menor">{f.operaciones === 1 ? "1 cobro" : `${f.operaciones} cobros`}</span>}
            </div>
          ))}
          <div className="efectivo-caja aparte">
            <Campo etiqueta="Efectivo que queda en caja (€)" id="cc_queda" ancho={2}><input id="cc_queda" type="number" step="0.01" min="0" value={queda ?? String(propuesto)} onChange={(e) => setQueda(e.target.value)} /></Campo>
            {conEfectivo && retirado >= 0 && <span>Retirada <strong>{eur(retirado)}</strong></span>}
          </div>
          <div className="rejilla"><Campo etiqueta="Nota" id="cc_nota" ancho={6}><input id="cc_nota" maxLength={1000} value={nota} onChange={(e) => setNota(e.target.value)} /></Campo></div>
        </>
      )}
    </Modal>
  );
}
