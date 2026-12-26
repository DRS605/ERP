import { useCallback, useEffect, useState } from "react";
import { AsientoDocumento } from "../components/AsientoDocumento";
import { Confirmacion } from "../components/BajaTercero";
import { useCuentasPropias } from "../components/CobroDeFactura";
import { DevolverEfectos, LiquidarEfectos, RenovarEfectos } from "../components/DialogosEfecto";
import { DialogoMotivo } from "../components/DialogoMotivo";
import { DatosDocumento } from "../components/DocumentoLeido";
import { Enlace } from "../components/Enlace";
import { Campo, Ficha } from "../components/Ficha";
import { Modal } from "../components/Modal";
import { TotalDocumento } from "../components/TotalDocumento";
import { api } from "../lib/cliente";
import { colorEfecto, deEfecto, gestionaEfectos, nombreClase, RUTA_EFECTOS, seDevuelve, seLiquida, seRenueva, type Efecto, type EfectoRelacionado } from "../lib/efectos";
import { eur, fecha as dia, fechaHora } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { formatearIban } from "../lib/iban";
import { rutaDeDocumento, type SentidoCartera } from "../lib/operaciones";
import { useToast } from "../lib/toast";

type Dialogo = "liquidar" | "devolver" | "renovar" | "entregar" | "restituir" | "anular";
const formulario = (e: Efecto) => ({
  numero: e.numero, fecha: e.fecha, vencimiento: e.vencimiento, aLaOrden: e.aLaOrden, cruzado: e.cruzado, entidad: e.entidad ?? "", iban: e.iban ? formatearIban(e.iban) : "", cuenta: e.cuentaBancariaId ?? "", notas: e.notas ?? "",
});

/** Un pagaré, un cheque o una letra: sus datos, los vencimientos que documenta y lo que ha pasado con él. */
export function FichaEfecto({ id, onCerrar, onCambio, onAbrir, onSentido }: {
  id: string; onCerrar: () => void; onCambio: () => void; onAbrir: (id: string) => void; /** Recibido o emitido: al cerrarla se vuelve a la lista de los suyos. */ onSentido: (s: SentidoCartera) => void;
}) {
  const toast = useToast();
  const cuentas = useCuentasPropias(true);
  const [e, setE] = useState<Efecto | null>(null);
  const [form, setForm] = useState<ReturnType<typeof formulario> | null>(null);
  const [error, setError] = useState("");
  const [dialogo, setDialogo] = useState<Dialogo | null>(null);
  const [entrega, setEntrega] = useState(hoyIso());
  const poner = useCallback((x: Efecto) => { setE(x); setForm(formulario(x)); }, []);
  useEffect(() => {
    let vigente = true;
    api.get<Efecto>(`${RUTA_EFECTOS}/${id}`).then((x) => { if (vigente) { poner(x); onSentido(x.sentido); } }).catch((x: Error) => vigente && setError(x.message));
    return () => { vigente = false; };
  }, [id, poner, onSentido]);
  if (error) return <Ficha titulo="Pagaré o cheque" soloLectura onGuardar={() => undefined} onCerrar={onCerrar} pestanas={[{ id: "datos", titulo: "Datos", contenido: <p className="aviso error" role="alert">{error}</p> }]} />;
  if (!e || !form) return <p className="muted">Cargando…</p>;

  const compra = e.sentido === "Pago";
  const puede = gestionaEfectos(e.sentido);
  const edita = puede && e.estado === "EnCartera";
  const campo = (nombre: "numero" | "fecha" | "vencimiento" | "entidad" | "iban" | "cuenta" | "notas") => (x: { target: { value: string } }) => setForm((f) => f && { ...f, [nombre]: x.target.value });
  function tras(x: Efecto, aviso: string) { poner(x); setDialogo(null); toast(aviso, "ok"); onCambio(); }
  const enviar = async (que: string, cuerpo: object, aviso: string) => tras(await api.post<Efecto>(`${RUTA_EFECTOS}/${id}/${que}`, cuerpo), aviso);
  const probar = (que: Promise<unknown>) => { que.catch((x: Error) => { setDialogo(null); toast(x.message, "err"); }); };
  async function guardar() {
    tras(await api.put<Efecto>(`${RUTA_EFECTOS}/${id}`, {
      numero: form!.numero, fecha: form!.fecha, vencimiento: form!.vencimiento, aLaOrden: form!.aLaOrden, cruzado: form!.cruzado, entidad: form!.entidad.trim() || null, iban: form!.iban.trim() || null,
      cuentaBancariaId: form!.cuenta || null, notas: form!.notas.trim() || null,
    }), "Cambios guardados.");
  }

  const relacionados = (lista: EfectoRelacionado[] | null) => !!lista?.length && lista.map((x, i) => (
    <span key={x.id}>{i > 0 && ", "}<button type="button" className="enlace" onClick={() => onAbrir(x.id)}>{x.nombre}</button> ({dia(x.vencimiento)}, {eur(x.importe)})</span>
  ));
  const operacion = (o: Efecto["operacion"], ruta: string) => o && <Enlace a={`/${ruta}/${o.id}`} className="mono">{o.numero ?? "Ver"}</Enlace>;
  const banco = compra ? "pagos" : "cobros";
  const partidas = e.partidas ?? [];
  const datos = (
    <>
      {e.motivoAnulacion && <p className="aviso" role="note"><span>Anulado: {e.motivoAnulacion}.</span></p>}
      <DatosDocumento datos={[
        [compra ? "Proveedor" : "Cliente", e.terceroId ? <Enlace a={`/${compra ? "proveedores" : "clientes"}/${e.terceroId}`}>{e.tercero}</Enlace> : e.tercero],
        ["Registro", `${e.registro}, por ${e.creadoPor}, ${fechaHora(e.creadoEn)}`],
        ["Entregado", e.fechaEntrega && dia(e.fechaEntrega)],
        [compra ? "Cargado" : "Cobrado", e.fechaLiquidacion && <>{dia(e.fechaLiquidacion)}, {operacion(e.operacion, banco)}</>],
        ["Devuelto", e.fechaDevolucion && <>{dia(e.fechaDevolucion)}{e.motivoDevolucion && `: ${e.motivoDevolucion}`}{e.operacionDevolucion && <>, {operacion(e.operacionDevolucion, e.fechaLiquidacion ? banco : "movimientos-tesoreria")}</>}</>],
        ["Gastos de devolución", e.gastosDevolucion > 0 && `${eur(e.gastosDevolucion)}${e.gastosRepercutidos ? ", reclamados al cliente" : ""}`],
        ["Sustituye a", relacionados(e.renueva)], ["Renovado por", relacionados(e.renovadoPor)],
        ...(edita ? [] : [
          ["Número", <span className="mono" key="n">{e.numero}</span>], [compra ? "Fecha de emisión" : "Fecha de recepción", dia(e.fecha)], ["Vencimiento", dia(e.vencimiento)], ["Entidad", e.entidad],
          ["IBAN del librador", e.iban && <span className="mono" key="i">{formatearIban(e.iban)}</span>], ["Cuenta bancaria", e.cuenta], ["Cláusulas", [e.aLaOrden ? "A la orden" : "No a la orden", e.cruzado && "Cruzado"].filter(Boolean).join(", ")],
        ] as [string, React.ReactNode][]),
      ]} />
      {puede && (
        <div className="rejilla">
          {edita && (
            <>
              <Campo etiqueta="Número" id="fe_numero" obligatorio><input id="fe_numero" className="mono" maxLength={25} value={form.numero} onChange={campo("numero")} /></Campo>
              <Campo etiqueta={compra ? "Fecha de emisión" : "Fecha de recepción"} id="fe_fecha"><input id="fe_fecha" type="date" value={form.fecha} onChange={campo("fecha")} /></Campo>
              <Campo etiqueta="Vencimiento" id="fe_vence"><input id="fe_vence" type="date" value={form.vencimiento} onChange={campo("vencimiento")} /></Campo>
              <Campo etiqueta={compra ? "Cuenta de cargo" : "Cuenta de ingreso"} id="fe_cuenta">
                <select id="fe_cuenta" value={form.cuenta} onChange={campo("cuenta")}>
                  <option value="">Sin asignar</option>
                  {cuentas.map((c) => <option key={c.id} value={c.id}>{c.alias}</option>)}
                  {e.cuentaBancariaId && !cuentas.some((c) => c.id === e.cuentaBancariaId) && <option value={e.cuentaBancariaId}>{e.cuenta}</option>}
                </select>
              </Campo>
              {!compra && <Campo etiqueta="Entidad" id="fe_entidad"><input id="fe_entidad" maxLength={100} value={form.entidad} onChange={campo("entidad")} /></Campo>}
              {!compra && <Campo etiqueta="IBAN del librador" id="fe_iban" ancho={4}><input id="fe_iban" className="mono" maxLength={42} value={form.iban} onChange={campo("iban")} /></Campo>}
              <div className="campo-entero casillas-efecto">
                <label className="casilla"><input type="checkbox" checked={form.aLaOrden} onChange={(x) => setForm({ ...form, aLaOrden: x.target.checked })} /> A la orden</label>
                {e.clase === "Cheque" && <label className="casilla"><input type="checkbox" checked={form.cruzado} onChange={(x) => setForm({ ...form, cruzado: x.target.checked })} /> Cheque cruzado</label>}
              </div>
            </>
          )}
          <Campo etiqueta="Observaciones" id="fe_notas" ancho={6}><textarea id="fe_notas" rows={2} maxLength={500} value={form.notas} onChange={campo("notas")} /></Campo>
        </div>
      )}
      {!puede && e.notas && <DatosDocumento datos={[["Observaciones", e.notas]]} />}
      <h3 className="seccion-ficha">Vencimientos</h3>
      <div className="tabla-desplazable">
        <table className="tabla-ficha" aria-label="Vencimientos">
          <thead><tr><th>Documento</th><th className="num">Importe</th></tr></thead>
          <tbody>
            {partidas.map((p) => {
              const ruta = rutaDeDocumento(p);
              return (
                <tr key={p.id}>
                  <td data-titulo="Documento">{ruta ? <Enlace a={ruta} className="mono entero">{p.documento}</Enlace> : <span className="entero">{p.documento}</span>}{p.descripcion !== p.documento && <span className="dato-menor">{p.descripcion.slice(p.documento.length + 3)}</span>}</td>
                  <td data-titulo="Importe" className="num">{eur(p.importe)}</td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      <div className="totales-documento"><TotalDocumento etiqueta="Importe" valor={eur(e.importe)} fuerte /></div>
    </>
  );

  return (
    <>
      <Ficha titulo={`${nombreClase(e.clase)} ${e.numero}`} soloLectura={!puede} sigueAbierta onGuardar={guardar} onCerrar={onCerrar}
        pestanas={[
          { id: "datos", titulo: "Datos", contenido: datos },
          { id: "contabilidad", titulo: "Contabilidad", contenido: <AsientoDocumento ruta={`${RUTA_EFECTOS}/${id}/asiento`} version={e} etiqueta="Asiento" vacio={e.clase === "Cheque" ? "Se contabiliza al registrar su cobro o su cargo." : "Sin contabilizar."} /> },
        ]}
        subtitulo={<><strong>{eur(e.importe)}</strong><span>· {e.tercero}</span><span>· Vence el {dia(e.vencimiento)}</span><span className={`pill ${colorEfecto(e)}`}>{e.situacion}{e.diasVencido > 0 && ` ${e.diasVencido} d`}</span></>}
        principal={puede && seLiquida(e) ? { texto: compra ? "Registrar cargo" : "Registrar cobro", onHacer: () => setDialogo("liquidar") } : undefined}
        acciones={puede && (
          <>
            {compra && e.estado !== "Anulado" && (e.fechaEntrega
              ? <button type="button" className="btn small ghost" onClick={() => probar(enviar("entregar", { quitar: true }, "Entrega eliminada."))}>Quitar la entrega</button>
              : <button type="button" className="btn small secondary" onClick={() => setDialogo("entregar")}>Registrar entrega</button>)}
            {seDevuelve(e) && <button type="button" className="btn small secondary" onClick={() => setDialogo("devolver")}>Registrar devolución</button>}
            {seRenueva(e) && <button type="button" className="btn small secondary" onClick={() => setDialogo("renovar")}>Renovar</button>}
            {e.estado === "Devuelto" && !e.operacionDevolucion && <button type="button" className="btn small ghost" onClick={() => setDialogo("restituir")}>Deshacer devolución</button>}
            {seLiquida(e) && <button type="button" className="btn small ghost peligro" onClick={() => setDialogo("anular")}>Anular</button>}
          </>
        )}
      />
      {dialogo === "liquidar" && <LiquidarEfectos efectos={[e]} onCerrar={() => setDialogo(null)} onHecho={([x]) => tras(x, compra ? "Cargo registrado." : "Cobro registrado.")} />}
      {dialogo === "devolver" && <DevolverEfectos efectos={[e]} onCerrar={() => setDialogo(null)} onHecho={([x]) => tras(x, "Devolución registrada.")} />}
      {dialogo === "renovar" && (
        <RenovarEfectos efectos={[e]} onCerrar={() => setDialogo(null)}
          onHecho={(nuevos) => { setDialogo(null); toast(nuevos.length === 1 ? `Renovado por ${nuevos[0].nombre}.` : `Renovado por ${nuevos.length} efectos.`, "ok"); onCambio(); onAbrir(nuevos[0].id); }} />
      )}
      {dialogo === "entregar" && (
        <Modal titulo={`Entrega ${deEfecto(e)}`} ancho={420} textoGuardar="Registrar entrega" onGuardar={() => enviar("entregar", { fecha: entrega || null }, "Entrega registrada.")} onCerrar={() => setDialogo(null)}>
          <Campo etiqueta="Fecha de entrega" id="fe_entrega" ancho={6}><input id="fe_entrega" type="date" value={entrega} max={hoyIso()} onChange={(x) => setEntrega(x.target.value)} /></Campo>
        </Modal>
      )}
      {dialogo === "restituir" && (
        <Confirmacion titulo="Deshacer devolución" textoAceptar="Deshacer" onCancelar={() => setDialogo(null)} onAceptar={() => probar(enviar("restituir", {}, "El efecto vuelve a la cartera."))}>
          El efecto vuelve a la cartera y documenta de nuevo sus vencimientos.
        </Confirmacion>
      )}
      {dialogo === "anular" && (
        <DialogoMotivo titulo={`Anular ${e.nombre}`} textoAceptar="Anular" onAceptar={(motivo) => enviar("anular", { motivo }, "Efecto anulado.")} onCancelar={() => setDialogo(null)}>
          Sus vencimientos vuelven a quedar pendientes y se revierte su asiento.
        </DialogoMotivo>
      )}
    </>
  );
}
