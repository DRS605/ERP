import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { eur, fecha } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { actividadDe, nombrePeriodo, resultadoEnPalabras, type DestinoPlastico, type LineaAsientoPlastico, type LiquidacionPlastico, type PeriodoPlastico } from "../lib/modelo592";
import { sesion } from "../lib/sesion";
import { Confirmacion } from "./BajaTercero";
import type { BancoPropio } from "./CondicionesEmpresa";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

/** Lo que se apuntaría en el diario. */
export function AsientoPrevisto({ lineas }: { lineas: LineaAsientoPlastico[] }) {
  return (
    <table className="tabla-ficha" aria-label="Asiento">
      <thead><tr><th>Cuenta</th><th>Nombre</th><th className="num">Debe</th><th className="num">Haber</th></tr></thead>
      <tbody>
        {lineas.map((l, i) => (
          <tr key={i}>
            <td className="mono">{l.cuenta}</td>
            <td>{l.nombre}</td>
            <td className="num">{l.debe ? eur(l.debe) : ""}</td>
            <td className="num">{l.haber ? eur(l.haber) : ""}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

/** Registra que un periodo ya se ha presentado en la Agencia Tributaria. */
export function PresentarPlastico({ p, destino, onHecho, onCerrar }: { p: PeriodoPlastico; destino: DestinoPlastico; onHecho: (l: LiquidacionPlastico) => void; onCerrar: () => void }) {
  const hoy = hoyIso();
  const conAsiento = !!p.asiento && p.asiento.lineas.length > 0 && !p.asiento.impedimento;
  const [f, setF] = useState({ fecha: hoy, justificante: "", nrc: "", iban: "", contabilizar: conAsiento && !faltaPorContabilizar(p), fechaAsiento: p.hasta });
  const set = (c: Partial<typeof f>) => setF((x) => ({ ...x, ...c }));
  const [bancos, setBancos] = useState<BancoPropio[]>([]);
  useEffect(() => {
    if (destino === "Devolver") api.get<BancoPropio[]>("/tesoreria/cuentas-bancarias/opciones").then((b) => setBancos(Array.isArray(b) ? b.filter((x) => x.activa) : [])).catch(() => setBancos([]));
  }, [destino]);
  const a = actividadDe(p.actividad);

  async function presentar() {
    onHecho(await api.post<LiquidacionPlastico>("/impuesto-plastico/presentadas", {
      actividad: p.actividad, ejercicio: p.ejercicio, periodo: p.periodo, fecha: f.fecha, destino, justificante: f.justificante.trim() || null,
      nrc: destino === "Ingresar" ? f.nrc.trim() || null : null, iban: destino === "Devolver" ? f.iban.trim() || null : null,
      contabilizar: f.contabilizar && conAsiento, fechaAsiento: f.contabilizar && conAsiento ? f.fechaAsiento || null : null,
    }));
  }

  return (
    <Modal titulo={`${a.modelo} · ${nombrePeriodo(p.periodo, p.ejercicio)}`} ancho={680} onCerrar={onCerrar} onGuardar={presentar} textoGuardar="Registrar como presentada">
      <p className="nota-campo" role="note">
        Se guardan las casillas y el libro del periodo. La presentación se hace en la sede de la Agencia Tributaria: {resultadoEnPalabras({ destino, resultado: p.casillas.resultado })}.
      </p>
      <div className="rejilla">
        <Campo etiqueta="Presentada el" id="pp_fecha" ancho={2} obligatorio><input id="pp_fecha" type="date" max={hoy} value={f.fecha} onChange={(e) => set({ fecha: e.target.value })} /></Campo>
        <Campo etiqueta="Número de justificante" id="pp_justificante" ancho={destino === "Ingresar" ? 2 : 4}><input id="pp_justificante" className="mono" maxLength={30} value={f.justificante} onChange={(e) => set({ justificante: e.target.value })} /></Campo>
        {destino === "Ingresar" && <Campo etiqueta="NRC del pago" id="pp_nrc" ancho={2}><input id="pp_nrc" className="mono" maxLength={30} value={f.nrc} onChange={(e) => set({ nrc: e.target.value })} /></Campo>}
        {destino === "Devolver" && (
          <Campo etiqueta="IBAN para la devolución" id="pp_iban" ancho={6}>
            <input id="pp_iban" className="mono" list="pp_ibanes" value={f.iban} onChange={(e) => set({ iban: e.target.value })} />
            <datalist id="pp_ibanes">{bancos.map((b) => <option key={b.id} value={b.iban}>{b.alias}</option>)}</datalist>
          </Campo>
        )}
        {conAsiento && (
          <>
            <div className="campo campo-casilla ancho-4">
              <label className="casilla" htmlFor="pp_contabilizar"><input id="pp_contabilizar" type="checkbox" checked={f.contabilizar} onChange={(e) => set({ contabilizar: e.target.checked })} />Contabilizarla</label>
            </div>
            {f.contabilizar && <Campo etiqueta="Fecha del asiento" id="pp_fecha_asiento"><input id="pp_fecha_asiento" type="date" value={f.fechaAsiento} onChange={(e) => set({ fechaAsiento: e.target.value })} /></Campo>}
          </>
        )}
      </div>
      {conAsiento && f.contabilizar && <AsientoPrevisto lineas={p.asiento!.lineas} />}
      {p.asiento?.impedimento && <p className="aviso">{p.asiento.impedimento}</p>}
    </Modal>
  );
}

/** Fabricante: la cuota la van apuntando las facturas. Si en la 4755 hay menos, faltan facturas por contabilizar. */
export const faltaPorContabilizar = (p: PeriodoPlastico) =>
  p.actividad === "Fabricante" && !p.asiento?.impedimento && p.asiento?.enFacturas !== null && p.asiento?.enFacturas !== undefined
  && Math.abs(p.casillas.cuota - p.casillas.deduccion - p.asiento.enFacturas) > Math.max(1, p.casillas.cuota * 0.02);

/** Las declaraciones presentadas, con su justificante, su pago y su anulación. */
export function PresentadasPlastico({ lista, abierta, onAbrir, onCambio }: { lista: LiquidacionPlastico[]; abierta: string; onAbrir: (l: LiquidacionPlastico) => void; onCambio: (mensaje: string) => void }) {
  const puede = sesion.tienePermiso("contabilidad.gestionar");
  const [verAnuladas, setVerAnuladas] = useState(false);
  const [completando, setCompletando] = useState<LiquidacionPlastico | null>(null);
  const [pagando, setPagando] = useState<LiquidacionPlastico | null>(null);
  const [anulando, setAnulando] = useState<LiquidacionPlastico | null>(null);
  const anuladas = lista.filter((l) => l.estado === "Anulada").length;
  const visibles = lista.filter((l) => verAnuladas || l.estado !== "Anulada").slice().reverse();

  return (
    <section className="tarjeta-lista tarjeta-seccion" aria-label="Presentadas">
      <div className="cabecera-tarjeta en-linea">
        <h2>Presentadas</h2>
        {anuladas > 0 && <label className="casilla sin-margen"><input type="checkbox" checked={verAnuladas} onChange={(e) => setVerAnuladas(e.target.checked)} />Ver anuladas ({anuladas})</label>}
      </div>
      {visibles.length === 0 ? <p className="vacio-ficha">Sin registros.</p> : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha" aria-label="Declaraciones presentadas">
            <thead><tr><th>Periodo</th><th>Presentada</th><th>Justificante</th><th className="num">Kg de base</th><th>Resultado</th><th>Estado</th><th>Asientos</th><th aria-label="Acciones" /></tr></thead>
            <tbody>
              {visibles.map((l) => {
                const sePaga = l.destino === "Ingresar" || l.destino === "Devolver";
                return (
                  <tr key={l.id}>
                    <td data-titulo="Periodo"><span><button type="button" className="enlace" aria-current={l.id === abierta || undefined} onClick={() => onAbrir(l)}>{nombrePeriodo(l.periodo, l.ejercicio)}</button><span className="dato-menor">{l.cip}</span></span></td>
                    <td data-titulo="Presentada">{fecha(l.fecha)}</td>
                    <td data-titulo="Justificante" className="mono"><span>{l.justificante ?? "—"}{l.nrc && <span className="dato-menor">NRC {l.nrc}</span>}</span></td>
                    <td data-titulo="Kg de base" className="num">{l.kgNoReciclado.toLocaleString("es-ES", { minimumFractionDigits: 3 })}</td>
                    <td data-titulo="Resultado">
                      <span>
                        {resultadoEnPalabras(l)}
                        {l.destino === "Compensar" && l.estado !== "Anulada" && <span className="dato-menor">{l.aFavor > 0 ? `Pendiente: ${eur(l.aFavor)}, hasta el ${fecha(l.caduca)}` : "Compensado"}</span>}
                      </span>
                    </td>
                    <td data-titulo="Estado">
                      <span className={l.estado === "Anulada" ? "pill err" : l.fechaPago || !sePaga ? "pill ok" : "pill warn"}>
                        {l.estado === "Anulada" ? "Anulada" : !sePaga ? "Presentada" : l.fechaPago ? `${l.destino === "Ingresar" ? "Pagada" : "Cobrada"} el ${fecha(l.fechaPago)}` : l.destino === "Ingresar" ? "Pendiente de pago" : "Pendiente de cobro"}
                      </span>
                    </td>
                    <td data-titulo="Asientos" className="mono">{[l.asientoNumero, l.pagoNumero].filter((n) => n !== null).join(" y ") || "—"}</td>
                    <td className="acciones-fila">
                      {puede && l.estado !== "Anulada" && (
                        <>
                          {sePaga && !l.fechaPago && <button type="button" className="btn small" onClick={() => setPagando(l)}>{l.destino === "Ingresar" ? "Pagar" : "Cobrar"}</button>}
                          <button type="button" className="btn small secondary" onClick={() => setCompletando(l)}>Justificante</button>
                          <button type="button" className="btn small secondary" onClick={() => setAnulando(l)}>Anular</button>
                        </>
                      )}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
      {completando && <Completar l={completando} onCerrar={() => setCompletando(null)} onHecho={() => { setCompletando(null); onCambio("Justificante guardado."); }} />}
      {pagando && <Pagar l={pagando} onCerrar={() => setPagando(null)} onHecho={() => { setPagando(null); onCambio(pagando.destino === "Ingresar" ? "Pago registrado." : "Cobro registrado."); }} />}
      {anulando && (
        <Confirmacion titulo={`Anular la declaración de ${nombrePeriodo(anulando.periodo, anulando.ejercicio).toLowerCase()}`} textoAceptar="Anular" peligro onCancelar={() => setAnulando(null)}
          onAceptar={async () => {
            await api.post(`/impuesto-plastico/presentadas/${anulando.id}/anular`, {});
            setAnulando(null);
            onCambio("Declaración anulada: el periodo se puede volver a presentar.");
          }}>
          El periodo vuelve a quedar abierto{anulando.asientoNumero || anulando.pagoNumero ? " y sus asientos se deshacen con otros contrarios" : ""}. La declaración presentada en la Agencia Tributaria se debe rectificar en su sede.
        </Confirmacion>
      )}
    </section>
  );
}

function Completar({ l, onHecho, onCerrar }: { l: LiquidacionPlastico; onHecho: () => void; onCerrar: () => void }) {
  const [justificante, setJustificante] = useState(l.justificante ?? "");
  const [nrc, setNrc] = useState(l.nrc ?? "");
  return (
    <Modal titulo={`Justificante · ${nombrePeriodo(l.periodo, l.ejercicio)}`} onCerrar={onCerrar}
      onGuardar={async () => { await api.put(`/impuesto-plastico/presentadas/${l.id}`, { justificante: justificante.trim() || null, nrc: nrc.trim() || null }); onHecho(); }}>
      <div className="rejilla">
        <Campo etiqueta="Número de justificante" id="cp_justificante" ancho={l.destino === "Ingresar" ? 3 : 6}><input id="cp_justificante" className="mono" maxLength={30} value={justificante} onChange={(e) => setJustificante(e.target.value)} /></Campo>
        {l.destino === "Ingresar" && <Campo etiqueta="NRC del pago" id="cp_nrc" ancho={3}><input id="cp_nrc" className="mono" maxLength={30} value={nrc} onChange={(e) => setNrc(e.target.value)} /></Campo>}
      </div>
    </Modal>
  );
}

function Pagar({ l, onHecho, onCerrar }: { l: LiquidacionPlastico; onHecho: () => void; onCerrar: () => void }) {
  const ingreso = l.destino === "Ingresar";
  const [dia, setDia] = useState(hoyIso());
  const [cuenta, setCuenta] = useState("572");
  return (
    <Modal titulo={`${ingreso ? "Pagar" : "Cobrar"} ${eur(Math.abs(l.resultado))} · ${nombrePeriodo(l.periodo, l.ejercicio)}`} onCerrar={onCerrar} textoGuardar={ingreso ? "Registrar pago" : "Registrar cobro"}
      onGuardar={async () => { await api.post(`/impuesto-plastico/presentadas/${l.id}/pago`, { fecha: dia, cuentaBanco: cuenta.trim() || null }); onHecho(); }}>
      <div className="rejilla">
        <Campo etiqueta={ingreso ? "Pagada el" : "Cobrada el"} id="pg_fecha" ancho={3} obligatorio><input id="pg_fecha" type="date" max={hoyIso()} value={dia} onChange={(e) => setDia(e.target.value)} /></Campo>
        <Campo etiqueta="Cuenta contable del banco" id="pg_cuenta" ancho={3}><input id="pg_cuenta" className="mono" inputMode="numeric" maxLength={12} value={cuenta} onChange={(e) => setCuenta(e.target.value)} /></Campo>
      </div>
    </Modal>
  );
}
