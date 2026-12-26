import { useEffect, useRef, useState } from "react";
import { api } from "../lib/cliente";
import { eur, fecha as dia, fechaHora } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { descargarListado } from "../lib/listadoTerceros";
import { redondear } from "../lib/redondeo";
import { ivaIncluido } from "../lib/remesas";
import {
  cuantasTransferencias, RUTA_REMESAS_PAGO, type AvisoDePago, type MotivoRechazo, type PorRechazar, type PropuestaPago, type RechazoLeido, type RechazosLeidos, type RemesaPago,
} from "../lib/remesasPago";
import { FacturaDeLaEntidad } from "./DialogosRemesa";
import { Campo } from "./Ficha";
import { MarcaFilas, marcarFilas } from "./MarcaFilas";
import { Modal } from "./Modal";
import { TotalDocumento } from "./TotalDocumento";

/** Un importe escrito, o cero. */
const num = (s: string) => Number(s) || 0;
const deImporte = (n: number) => (n > 0 ? String(n) : "");

/** El pago de las transferencias que el banco ya ha cargado, con su comisión. */
export function PagarRemesa({ remesa: r, onCerrar, onHecho }: { remesa: RemesaPago; onCerrar: () => void; onHecho: (r: RemesaPago) => void }) {
  const cargos = [...new Set((r.lineas ?? []).filter((l) => l.estado === "Incluida" && !l.movimientoId).map((l) => l.fechaCargo))].sort();
  const hoy = hoyIso();
  const confirming = r.formato === "Confirming";
  // Los que ya se han cargado o, si aún no hay ninguno, los del primer día.
  const [hasta, setHasta] = useState(!cargos[0] || cargos[0] <= hoy ? hoy : cargos[0]);
  const [cargo, setCargo] = useState<"cargo" | "unico">("cargo");
  const [diaCargo, setDiaCargo] = useState(hoy);
  const [propuesta, setPropuesta] = useState<PropuestaPago | null>(null);
  const [comisiones, setComisiones] = useState("");
  const [iva, setIva] = useState("");
  const [factura, setFactura] = useState("");
  const [error, setError] = useState("");
  useEffect(() => {
    if (!hasta) return undefined;
    let vigente = true;
    api.get<PropuestaPago>(`${RUTA_REMESAS_PAGO}/${r.id}/propuesta?hasta=${hasta}`).then((p) => {
      if (!vigente) return;
      setPropuesta(p); setError(""); setComisiones(deImporte(p.comisiones)); setIva(deImporte(p.iva));
    }).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [r.id, hasta]);
  const nominal = propuesta?.nominal ?? 0;
  async function registrar() {
    if (!hasta || (cargo === "unico" && !diaCargo)) throw new Error("Indica la fecha.");
    if (num(iva) > 0 && !factura.trim()) throw new Error("Indica el número de la factura de la entidad.");
    onHecho(await api.post<RemesaPago>(`${RUTA_REMESAS_PAGO}/${r.id}/pagar`, {
      fecha: cargo === "unico" ? diaCargo : null, hasta, gastos: num(comisiones) > 0 || num(iva) > 0 ? { comisiones: num(comisiones), iva: num(iva), numeroFactura: factura.trim() || null } : null,
    }));
  }
  return (
    <Modal titulo={`Pago de la remesa ${r.numero}`} ancho={660} textoGuardar="Registrar pago" onGuardar={registrar} onCerrar={onCerrar}>
      <div className="rejilla">
        <Campo etiqueta="Pagos con cargo hasta" id="pr_hasta" ancho={2}><input id="pr_hasta" type="date" value={hasta} onChange={(e) => setHasta(e.target.value)} /></Campo>
        <Campo etiqueta="Fecha de cargo" id="pr_cargo" ancho={2}>
          <select id="pr_cargo" value={cargo} onChange={(e) => setCargo(e.target.value as typeof cargo)}><option value="cargo">{confirming ? "Según vencimiento" : "Según ejecución"}</option><option value="unico">Fecha única</option></select>
        </Campo>
        {cargo === "unico" && <Campo etiqueta="Día del cargo" id="pr_dia" ancho={2}><input id="pr_dia" type="date" value={diaCargo} onChange={(e) => setDiaCargo(e.target.value)} /></Campo>}
        <Campo etiqueta="Comisiones (€)" id="pr_comisiones" ancho={2}><input id="pr_comisiones" type="number" min="0" step="0.01" value={comisiones} onChange={(e) => setComisiones(e.target.value)} /></Campo>
        <FacturaDeLaEntidad id="pr" iva={iva} factura={factura} conFicha={r.entidadConFicha} onIva={setIva} onFactura={setFactura} />
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {hasta > hoy && cargo === "cargo" && cargos.some((c) => c > hoy && c <= hasta) && <p className="aviso" role="note"><span>Incluye pagos con cargo posterior a hoy, que se registran con esa fecha.</span></p>}
      <div className="totales-documento">
        <TotalDocumento etiqueta={cuantasTransferencias(propuesta?.transferencias ?? 0, r.formato)} valor={eur(nominal)} />
        {num(comisiones) > 0 && <TotalDocumento etiqueta="Comisiones" valor={eur(num(comisiones))} />}
        {num(iva) > 0 && <TotalDocumento etiqueta="IVA de las comisiones" valor={eur(num(iva))} />}
        <TotalDocumento etiqueta="Cargo en cuenta" valor={eur(redondear(nominal + num(comisiones) + num(iva)))} fuerte />
      </div>
    </Modal>
  );
}

/** La fecha de ejecución y cómo la carga el banco, antes de entregarla. */
export function CambiarRemesaPago({ remesa: r, onCerrar, onHecho }: { remesa: RemesaPago; onCerrar: () => void; onHecho: (r: RemesaPago) => void }) {
  const [f, setF] = useState({ fecha: r.fechaEjecucion, cargoUnico: r.cargoUnico, inmediata: r.inmediata });
  async function guardar() {
    if (!f.fecha) throw new Error("Indica la fecha.");
    onHecho(await api.put<RemesaPago>(`${RUTA_REMESAS_PAGO}/${r.id}`, { fechaEjecucion: f.fecha, cargoUnico: f.cargoUnico, inmediata: f.inmediata }));
  }
  return (
    <Modal titulo={`Ejecución de la remesa ${r.numero}`} ancho={520} onGuardar={guardar} onCerrar={onCerrar}>
      <div className="rejilla">
        <Campo etiqueta={r.formato === "Confirming" ? "Pago desde" : "Fecha de ejecución"} id="cr_fecha" ancho={3}><input id="cr_fecha" type="date" min={hoyIso()} value={f.fecha} onChange={(e) => setF((x) => ({ ...x, fecha: e.target.value }))} /></Campo>
        <Campo etiqueta="Cargo en cuenta" id="cr_cargo" ancho={3}>
          <select id="cr_cargo" value={f.cargoUnico ? "unico" : "cada"} onChange={(e) => setF((x) => ({ ...x, cargoUnico: e.target.value === "unico" }))}><option value="unico">Un cargo por el total</option><option value="cada">Un cargo por transferencia</option></select>
        </Campo>
        {r.formato === "Transferencia" && <label className="casilla campo-entero"><input type="checkbox" checked={f.inmediata} onChange={(e) => setF((x) => ({ ...x, inmediata: e.target.checked }))} /> Transferencias inmediatas</label>}
      </div>
    </Modal>
  );
}

/** Los motivos de rechazo de una transferencia, con su código. */
function useMotivosRechazo(): MotivoRechazo[] {
  const [motivos, setMotivos] = useState<MotivoRechazo[]>([]);
  useEffect(() => { api.get<MotivoRechazo[]>(`${RUTA_REMESAS_PAGO}/motivos-rechazo`).then((m) => setMotivos(Array.isArray(m) ? m : [])).catch(() => undefined); }, []);
  return motivos;
}

/** Las transferencias que rechaza el banco, con el motivo y los gastos de cada una. */
function TablaRechazos({ pagos, motivos, onCambio }: { pagos: PorRechazar[]; motivos: MotivoRechazo[]; onCambio: (lineaId: string, cambio: Partial<PorRechazar>) => void }) {
  return (
    <div className="tabla-desplazable">
      <table className="tabla-ficha tabla-lineas" aria-label="Pagos rechazados">
        <thead><tr><th>Documento</th><th>Proveedor</th><th className="num">Importe</th><th>Motivo</th><th className="num">Gastos (€)</th></tr></thead>
        <tbody>
          {pagos.map((p) => (
            <tr key={p.lineaId}>
              <td data-titulo="Documento"><span className="mono">{p.documento}</span></td><td data-titulo="Proveedor">{p.proveedor}</td><td data-titulo="Importe" className="num">{eur(p.importe)}</td>
              <td data-titulo="Motivo">
                <div>
                  <select aria-label={`Motivo de ${p.documento}`} value={p.codigo} onChange={(e) => onCambio(p.lineaId, { codigo: e.target.value, motivo: "" })}>
                    <option value="">Otro motivo</option>
                    {motivos.map((m) => <option key={m.codigo} value={m.codigo}>{m.codigo} · {m.nombre}</option>)}
                    {p.codigo && !motivos.some((m) => m.codigo === p.codigo) && <option value={p.codigo}>{p.codigo}</option>}
                  </select>
                  {!p.codigo && <input aria-label={`Otro motivo de ${p.documento}`} maxLength={200} value={p.motivo} onChange={(e) => onCambio(p.lineaId, { motivo: e.target.value })} />}
                  {motivos.find((m) => m.codigo === p.codigo)?.revisarCuenta && <span className="dato-menor">Requiere revisar la cuenta bancaria del proveedor</span>}
                </div>
              </td>
              <td data-titulo="Gastos" className="num"><input className="num" aria-label={`Gastos de ${p.documento}`} type="number" min="0" step="0.01" value={p.gastos} onChange={(e) => onCambio(p.lineaId, { gastos: e.target.value })} /></td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

/** Lo común de registrar rechazos: la fecha y lo que cobra la entidad. */
function useRechazos(iniciales: PorRechazar[], { fecha: suya, porcentajeIva, conFicha }: { fecha: string; porcentajeIva: number | null; conFicha: boolean }) {
  const motivos = useMotivosRechazo();
  const [pagos, setPagos] = useState(iniciales);
  const [fecha, setFecha] = useState(suya);
  const [suIva, setSuIva] = useState<string | null>(null);
  const [factura, setFactura] = useState("");
  const gastos = redondear(pagos.reduce((t, p) => t + num(p.gastos), 0));
  const iva = suIva ?? deImporte(ivaIncluido(gastos, porcentajeIva));
  const nominal = redondear(pagos.reduce((t, p) => t + p.importe, 0));
  async function registrar(): Promise<number> {
    if (!fecha) throw new Error("Indica la fecha.");
    if (gastos > 0 && num(iva) > 0 && !factura.trim()) throw new Error("Indica el número de la factura de la entidad.");
    await api.post(`${RUTA_REMESAS_PAGO}/rechazos`, {
      pagos: pagos.map((p) => ({ lineaId: p.lineaId, codigo: p.codigo || null, motivo: p.motivo.trim() || null, gastos: num(p.gastos) })), fecha, iva: gastos > 0 ? num(iva) : 0, numeroFactura: factura.trim() || null,
    });
    return pagos.length;
  }
  const campos = (
    <>
      <div className="rejilla">
        <Campo etiqueta="Fecha del rechazo" id="rz_fecha" ancho={2}><input id="rz_fecha" type="date" value={fecha} onChange={(e) => setFecha(e.target.value)} /></Campo>
        {gastos > 0 && <FacturaDeLaEntidad id="rz" iva={iva} factura={factura} conFicha={conFicha} onIva={setSuIva} onFactura={setFactura} />}
      </div>
      {pagos.length > 0 && <TablaRechazos pagos={pagos} motivos={motivos} onCambio={(id, cambio) => setPagos((l) => l.map((p) => (p.lineaId === id ? { ...p, ...cambio } : p)))} />}
      <div className="totales-documento">
        <TotalDocumento etiqueta={pagos.length === 1 ? "1 pago" : `${pagos.length} pagos`} valor={eur(nominal)} fuerte={gastos === 0} />
        {gastos > 0 && <TotalDocumento etiqueta="Gastos de la entidad" valor={eur(-gastos)} />}
        {gastos > 0 && <TotalDocumento etiqueta="Abono en cuenta" valor={eur(redondear(nominal - gastos))} fuerte />}
      </div>
    </>
  );
  return { campos, registrar };
}

/** Registra las transferencias que el banco no ha podido pagar. */
export function RechazarPagos({ remesa: r, pagos, onCerrar, onHecho }: { remesa: RemesaPago; pagos: PorRechazar[]; onCerrar: () => void; onHecho: () => void }) {
  const { campos, registrar } = useRechazos(pagos, { fecha: hoyIso(), porcentajeIva: r.ivaComisiones, conFicha: r.entidadConFicha });
  return (
    <Modal titulo={`Pagos rechazados de la remesa ${r.numero}`} ancho={900} textoGuardar="Registrar rechazo" onGuardar={async () => { await registrar(); onHecho(); }} onCerrar={onCerrar}>
      {campos}
    </Modal>
  );
}

const suyos = (l: RechazoLeido[]): PorRechazar[] => l.filter((d) => !d.problema && d.lineaId).map((d) => ({
  lineaId: d.lineaId!, documento: d.documento, proveedor: d.proveedor, importe: d.importe ?? 0, codigo: d.codigo ?? "", motivo: d.codigo ? "" : d.motivo ?? "", gastos: "",
}));

/** Lee el fichero de estado de los pagos del banco (pain.002) y registra los rechazos que corresponden a pagos de la empresa. */
export function RechazosDelBanco({ onCerrar, onHecho }: { onCerrar: () => void; onHecho: (cuantos: number) => void }) {
  const [leidos, setLeidos] = useState<RechazosLeidos | null>(null);
  const [error, setError] = useState("");
  const [nombre, setNombre] = useState("");
  const entrada = useRef<HTMLInputElement>(null);
  async function leer(fichero: File | undefined) {
    if (!fichero) return;
    setNombre(fichero.name); setError(""); setLeidos(null);
    try {
      setLeidos(await api.post<RechazosLeidos>(`${RUTA_REMESAS_PAGO}/rechazos/leer`, { contenido: await fichero.text() }));
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo leer el fichero.");
    }
  }
  const elegir = (
    <p className="botones-lineas">
      <button type="button" className={`btn small ${leidos ? "secondary" : ""}`} onClick={() => entrada.current?.click()}>{nombre ? "Cambiar de fichero" : "Seleccionar fichero"}</button>
      <input ref={entrada} type="file" accept=".xml,text/xml,application/xml" hidden aria-label="Fichero de rechazos" onChange={(e) => { void leer(e.target.files?.[0]); e.target.value = ""; }} />
      {nombre && <span className="mono">{nombre}</span>}
    </p>
  );
  if (!leidos) {
    return (
      <Modal titulo="Importar rechazos del banco" ancho={620} onCerrar={onCerrar}>
        <p>Fichero SEPA de estado de las transferencias (pain.002).</p>
        {elegir}
        {error && <p className="aviso error" role="alert">{error}</p>}
      </Modal>
    );
  }
  return <RechazosDelFichero key={nombre} leidos={leidos} elegir={elegir} onCerrar={onCerrar} onHecho={onHecho} />;
}

function RechazosDelFichero({ leidos, elegir, onCerrar, onHecho }: { leidos: RechazosLeidos; elegir: React.ReactNode; onCerrar: () => void; onHecho: (cuantos: number) => void }) {
  const validos = suyos(leidos.rechazos);
  const problemas = leidos.rechazos.filter((d) => d.problema);
  const { campos, registrar } = useRechazos(validos, { fecha: leidos.fecha ?? hoyIso(), porcentajeIva: leidos.ivaComisiones, conFicha: leidos.entidadConFicha });
  return (
    <Modal titulo="Importar rechazos del banco" ancho={900} textoGuardar={validos.length === 1 ? "Registrar 1 rechazo" : `Registrar ${validos.length} rechazos`} onCerrar={onCerrar}
      onGuardar={validos.length === 0 ? undefined : async () => { onHecho(await registrar()); }}>
      {elegir}
      {leidos.fecha && <p>Fichero del {dia(leidos.fecha)}.</p>}
      {leidos.rechazos.length === 0 && <p className="vacio-ficha">El fichero no contiene rechazos.</p>}
      {validos.length > 0 && campos}
      {problemas.length > 0 && (
        <>
          <h3 className="seccion-ficha">No registrables</h3>
          <div className="tabla-desplazable">
            <table className="tabla-ficha" aria-label="Rechazos no registrables">
              <thead><tr><th>Pago</th><th>Proveedor</th><th>Remesa</th><th className="num">Importe</th><th>Incidencia</th></tr></thead>
              <tbody>
                {problemas.map((d, i) => (
                  <tr key={i}>
                    <td data-titulo="Pago" className="mono">{d.documento}</td><td data-titulo="Proveedor">{d.proveedor}</td><td data-titulo="Remesa">{d.remesaNumero}</td><td data-titulo="Importe" className="num">{d.importe === null ? "" : eur(d.importe)}</td>
                    <td data-titulo="Incidencia">{d.problema}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}
    </Modal>
  );
}

/** El aviso de pago a cada proveedor, por correo o impreso, con los documentos que se le pagan. */
export function AvisarProveedores({ remesa: r, onCerrar, onHecho }: { remesa: RemesaPago; onCerrar: () => void; onHecho: (r: RemesaPago, enviados: number, problemas: string[]) => void }) {
  const [avisos, setAvisos] = useState<AvisoDePago[] | null>(null);
  const [correos, setCorreos] = useState<Record<string, string>>({});
  const [elegidos, setElegidos] = useState<Set<string>>(new Set());
  const [error, setError] = useState("");
  useEffect(() => {
    let vigente = true;
    api.get<AvisoDePago[]>(`${RUTA_REMESAS_PAGO}/${r.id}/avisos`).then((l) => {
      if (!vigente) return;
      setAvisos(l);
      setCorreos(Object.fromEntries(l.map((a) => [a.transferencia, a.correos.join("; ")])));
      // A los que ya se ha avisado no se les repite, salvo que se marquen.
      setElegidos(new Set(l.filter((a) => a.correos.length > 0 && !a.avisadoEn && !a.motivo).map((a) => a.transferencia)));
    }).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [r.id]);
  const posibles = (avisos ?? []).filter((a) => !a.motivo);
  async function enviar() {
    const suyos = posibles.filter((a) => elegidos.has(a.transferencia));
    if (suyos.length === 0) throw new Error("Selecciona al menos un proveedor.");
    const sinCorreo = suyos.find((a) => !correos[a.transferencia]?.trim());
    if (sinCorreo) throw new Error(`Indica el correo de ${sinCorreo.proveedor}.`);
    const e = await api.post<{ enviados: number; problemas: string[]; remesa: RemesaPago }>(`${RUTA_REMESAS_PAGO}/${r.id}/avisos`, { avisos: suyos.map((a) => ({ transferencia: a.transferencia, email: correos[a.transferencia].trim() })) });
    if (e.enviados === 0 && e.problemas.length > 0) throw new Error(e.problemas.join(" "));
    onHecho(e.remesa, e.enviados, e.problemas);
  }
  const imprimir = (a: AvisoDePago) => { descargarListado(`${RUTA_REMESAS_PAGO}/${r.id}/avisos/pdf?transferencia=${encodeURIComponent(a.transferencia)}`, `aviso-de-pago-${a.transferencia}.pdf`).catch((e: Error) => setError(e.message)); };
  return (
    <Modal titulo={`Avisos de pago de la remesa ${r.numero}`} ancho={860} textoGuardar={elegidos.size === 1 ? "Enviar 1 aviso" : `Enviar ${elegidos.size} avisos`} onGuardar={elegidos.size > 0 ? enviar : undefined} onCerrar={onCerrar}>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {avisos === null && !error && <p className="muted">Cargando…</p>}
      {avisos && (
        <div className="tabla-desplazable">
          <table className="tabla-ficha tabla-lineas" aria-label="Avisos de pago">
            <thead>
              <tr>
                <th><MarcaFilas claves={posibles.map((a) => a.transferencia)} elegidos={elegidos} onMarcar={(c, m) => setElegidos((e) => marcarFilas(e, c, m))} etiqueta="Seleccionar todos" /></th>
                <th>Proveedor</th><th className="num">Documentos</th><th className="num">Importe</th><th>Correo electrónico</th><th aria-label="Acciones" />
              </tr>
            </thead>
            <tbody>
              {avisos.map((a) => (
                <tr key={a.transferencia}>
                  <td>{!a.motivo && <MarcaFilas claves={[a.transferencia]} elegidos={elegidos} onMarcar={(c, m) => setElegidos((e) => marcarFilas(e, c, m))} etiqueta={`Seleccionar ${a.proveedor}`} />}</td>
                  <td data-titulo="Proveedor"><div>{a.proveedor}{a.avisadoEn && <span className="dato-menor">Avisado el {fechaHora(a.avisadoEn)}</span>}{a.motivo && <span className="dato-menor">{a.motivo}</span>}</div></td>
                  <td data-titulo="Documentos" className="num">{a.documentos}</td><td data-titulo="Importe" className="num">{eur(a.importe)}</td>
                  <td data-titulo="Correo" className="correo-aviso">{!a.motivo && <input type="text" inputMode="email" aria-label={`Correo de ${a.proveedor}`} value={correos[a.transferencia] ?? ""} onChange={(e) => setCorreos((c) => ({ ...c, [a.transferencia]: e.target.value }))} />}</td>
                  <td className="acciones-fila">{!a.motivo && <button type="button" className="btn small ghost" aria-label={`Imprimir el aviso de ${a.proveedor}`} onClick={() => imprimir(a)}>Imprimir</button>}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </Modal>
  );
}
