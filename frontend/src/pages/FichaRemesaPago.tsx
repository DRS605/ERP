import { useCallback, useEffect, useMemo, useState } from "react";
import { AvisoAprobacion, pestanaAprobacion } from "../components/Aprobacion";
import { Confirmacion } from "../components/BajaTercero";
import { AvisarProveedores, CambiarRemesaPago, PagarRemesa, RechazarPagos } from "../components/DialogosRemesaPago";
import { DialogoMotivo } from "../components/DialogoMotivo";
import { DatosDocumento } from "../components/DocumentoLeido";
import { Enlace } from "../components/Enlace";
import { Campo, Ficha } from "../components/Ficha";
import { MarcaFilas, marcarFilas } from "../components/MarcaFilas";
import { Modal } from "../components/Modal";
import { TotalDocumento } from "../components/TotalDocumento";
import { useAprobaciones } from "../lib/aprobaciones";
import { api } from "../lib/cliente";
import { guardarFichero } from "../lib/deca";
import { eur, fecha, fechaHora } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { descargarListado } from "../lib/listadoTerceros";
import { rutaDeDocumento } from "../lib/operaciones";
import { redondear } from "../lib/redondeo";
import { conMovimientosPago, cuantasTransferencias, gestionaPagos, nombreFormatoPago, porRechazar, RUTA_REMESAS_PAGO, situacionRemesaPago, type LineaRemesaPago, type RemesaPago } from "../lib/remesasPago";
import { useToast } from "../lib/toast";

interface Props {
  id: string;
  onCerrar: () => void;
  /** Se ha presentado, pagado, rechazado o anulado. */
  onCambio: () => void;
}
type Dialogo = "cambiar" | "presentar" | "pagar" | "rechazar" | "quitar" | "avisar" | "anular";

/** Una remesa de pagos: las transferencias que lleva, lo que ha cargado el banco y lo que ha rechazado. */
export function FichaRemesaPago({ id, onCerrar, onCambio }: Props) {
  const toast = useToast();
  const [r, setR] = useState<RemesaPago | null>(null);
  const [error, setError] = useState("");
  const [dialogo, setDialogo] = useState<Dialogo | null>(null);
  const [elegidas, setElegidas] = useState<Set<string>>(new Set());
  const [notas, setNotas] = useState("");
  const [presentacion, setPresentacion] = useState(hoyIso());
  const poner = useCallback((x: RemesaPago) => { setR(x); setNotas(x.notas ?? ""); setElegidas(new Set()); }, []);
  const leer = useCallback(() => api.get<RemesaPago>(`${RUTA_REMESAS_PAGO}/${id}`), [id]);
  useEffect(() => {
    let vigente = true;
    leer().then((x) => vigente && poner(x)).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [leer, poner]);
  const aprobaciones = useAprobaciones("RemesaPago", id, r);
  const lineas = useMemo(() => r?.lineas ?? [], [r]);
  const marcadas = useMemo(() => lineas.filter((l) => elegidas.has(l.id)), [lineas, elegidas]);
  if (error) return <Ficha titulo="Remesa" soloLectura onGuardar={() => undefined} onCerrar={onCerrar} pestanas={[{ id: "pagos", titulo: "Pagos", contenido: <p className="aviso error" role="alert">{error}</p> }]} />;
  if (!r) return <p className="muted">Cargando…</p>;

  const puede = gestionaPagos() && r.situacion !== "Anulada";
  const s = situacionRemesaPago(r.situacion);
  const [espera, preparada, movida] = [r.situacion === "PendienteAprobacion", r.situacion === "Preparada", conMovimientosPago(r)];
  const enElBanco = !espera && !preparada && r.situacion !== "Anulada";
  const conRechazos = r.rechazado > 0 || lineas.some((l) => l.estado === "Rechazada");

  function tras(x: RemesaPago, aviso: string) { poner(x); setDialogo(null); toast(aviso, "ok"); onCambio(); }
  const enviar = async (que: string, cuerpo: object, aviso: string) => tras(await api.post<RemesaPago>(`${RUTA_REMESAS_PAGO}/${id}/${que}`, cuerpo), aviso);
  const probar = (que: Promise<unknown>) => { que.catch((e: Error) => { setDialogo(null); toast(e.message, "err"); }); };
  const releer = (aviso: string) => probar(leer().then((x) => tras(x, aviso)));
  async function descargar() {
    const f = await api.get<{ nombreArchivo: string; contenido: string }>(`${RUTA_REMESAS_PAGO}/${id}/fichero`);
    guardarFichero(new Blob([f.contenido], { type: "application/octet-stream" }), f.nombreArchivo);
  }

  const estado = (l: LineaRemesaPago) => (l.estado === "Rechazada" ? <span className="pill err">Rechazado</span> : l.estado === "Anulada" ? <span className="pill">Anulado</span> : l.movimientoId ? <span className="pill ok">Pagado</span> : <span className="pill">Pendiente</span>);
  const marcables = lineas.filter((l) => l.estado === "Incluida").map((l) => l.id);
  /** Se marca la transferencia entera: el banco la paga o la rechaza de una vez. */
  const marcar = (claves: string[], marcado: boolean) => {
    const suyas = new Set(lineas.filter((l) => claves.includes(l.id)).map((l) => l.transferencia));
    setElegidas((e) => marcarFilas(e, lineas.filter((l) => l.estado === "Incluida" && suyas.has(l.transferencia)).map((l) => l.id), marcado));
  };
  const primera = (l: LineaRemesaPago, i: number) => i === 0 || lineas[i - 1].transferencia !== l.transferencia;
  const juntas = (l: LineaRemesaPago) => lineas.filter((x) => x.transferencia === l.transferencia);
  const pagos = (
    <>
      {espera && <AvisoAprobacion solicitudes={aprobaciones} onResuelta={() => { probar(leer().then(poner)); onCambio(); }}>Requiere aprobación antes de entregarla al banco.</AvisoAprobacion>}
      {r.motivoAnulacion && <p className="aviso" role="note"><span>Anulada: {r.motivoAnulacion}.</span></p>}
      {marcadas.length > 0 && (
        <div className="barra-elegidos" role="toolbar" aria-label="Con los pagos seleccionados">
          <strong>{marcadas.length} {marcadas.length === 1 ? "seleccionado" : "seleccionados"} · {eur(redondear(marcadas.reduce((t, l) => t + l.importe, 0)))}</strong>
          {enElBanco && <button type="button" className="btn small" onClick={() => setDialogo("rechazar")}>Registrar rechazo</button>}
          {(espera || preparada) && marcadas.length < marcables.length && <button type="button" className="btn small secondary" onClick={() => setDialogo("quitar")}>Quitar de la remesa</button>}
          <button type="button" className="btn small ghost" onClick={() => setElegidas(new Set())}>Quitar la selección</button>
        </div>
      )}
      <div className="tabla-desplazable">
        <table className="tabla-ficha" aria-label="Pagos">
          <thead>
            <tr>
              {puede && <th><MarcaFilas claves={marcables} elegidos={elegidas} onMarcar={marcar} etiqueta="Seleccionar todos" /></th>}
              <th>Documento</th><th>Proveedor</th><th>Vencimiento</th><th>Cargo</th><th>Situación</th><th className="num">Importe</th>{r.agrupada && <th className="num">Transferencia</th>}
            </tr>
          </thead>
          <tbody>
            {lineas.map((l, i) => {
              const ruta = rutaDeDocumento({ tipo: l.tipoDocumento, documentoId: l.documentoId });
              const grupo = juntas(l);
              return (
                <tr key={l.id} className={i + 1 < lineas.length && !primera(lineas[i + 1], i + 1) ? "sigue" : undefined}>
                  {puede && <td>{l.estado === "Incluida" && <MarcaFilas claves={[l.id]} elegidos={elegidas} onMarcar={marcar} etiqueta={`Seleccionar ${l.descripcion}`} />}</td>}
                  <td data-titulo="Documento"><div>{ruta ? <Enlace a={ruta} className="mono entero">{l.referencia}</Enlace> : <span className="mono entero">{l.referencia}</span>}{l.importe < 0 ? <span className="dato-menor">Abono</span> : l.totalVencimientos > 1 && <span className="dato-menor">Plazo {l.numeroVencimiento} de {l.totalVencimientos}</span>}</div></td>
                  <td data-titulo="Proveedor"><div>{l.proveedorId ? <Enlace a={`/proveedores/${l.proveedorId}`}>{l.proveedorNombre}</Enlace> : l.proveedorNombre}{l.iban && <span className="dato-menor mono entero">{l.iban}</span>}{l.titular && <span className="dato-menor">{l.titular}</span>}</div></td>
                  <td data-titulo="Vencimiento">{fecha(l.fechaVencimiento)}</td><td data-titulo="Cargo">{fecha(l.fechaCargo)}</td>
                  <td data-titulo="Situación" className="situacion-oferta">
                    <div>
                      {estado(l)}
                      {l.estado === "Rechazada" && (
                        <span className="dato-menor">
                          {[l.fechaRechazo && fecha(l.fechaRechazo), l.codigoRechazo, l.motivoRechazo].filter(Boolean).join(" · ")}
                        </span>
                      )}
                      {l.revisarCuenta && l.proveedorId && <span className="dato-menor"><Enlace a={`/proveedores/${l.proveedorId}`}>Revisar cuenta bancaria</Enlace></span>}
                      {puede && l.estado === "Rechazada" && !l.operacionRechazoId && primera(l, i) && <button type="button" className="enlace" onClick={() => probar(enviar(`lineas/${l.id}/restituir`, {}, "Rechazo deshecho."))}>Deshacer</button>}
                      {l.avisadoEn && <span className="dato-menor">Avisado el {fechaHora(l.avisadoEn)}</span>}
                    </div>
                  </td>
                  <td data-titulo="Importe" className="num">{l.estado === "Incluida" ? <strong>{eur(l.importe)}</strong> : <s className="muted">{eur(l.importe)}</s>}</td>
                  {r.agrupada && <td data-titulo="Transferencia" className="num">{primera(l, i) && grupo.length > 1 && eur(redondear(grupo.reduce((t, x) => t + x.importe, 0)))}</td>}
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      <div className="totales-documento">
        <TotalDocumento etiqueta={cuantasTransferencias(r.transferencias, r.formato)} valor={eur(r.nominal)} />
        {conRechazos && <TotalDocumento etiqueta="Rechazado" valor={eur(-r.rechazado)} />}
        {puede && movida && r.porPagar > 0 && <TotalDocumento etiqueta="Pendiente de pago" valor={eur(r.porPagar)} />}
        <TotalDocumento etiqueta="Total" valor={eur(r.total)} fuerte />
      </div>
    </>
  );

  const ejecucion = r.primerCargo && r.ultimoCargo && r.primerCargo !== r.ultimoCargo ? `${fecha(r.primerCargo)} – ${fecha(r.ultimoCargo)}` : fecha(r.primerCargo ?? r.fechaEjecucion);
  const liquidacion = (
    <>
      <DatosDocumento datos={[
        ["Generada", `${fecha(r.creadoEn)} · ${r.creadoPor}`], ["Presentada", r.fechaPresentacion && fecha(r.fechaPresentacion)], ["Pagada", r.fechaPago && fecha(r.fechaPago)],
        ["Cuenta de cargo", r.cuentaBancariaId ? <Enlace a={`/cuentas-bancarias/${r.cuentaBancariaId}`}>{r.cuenta}</Enlace> : <span className="mono">{r.ibanCargo}</span>],
        [r.formato === "Confirming" ? "Pago" : "Ejecución", ejecucion], ["Formato", `${nombreFormatoPago(r.formato)}${r.inmediata ? " inmediata" : ""}`], ["Cargo en cuenta", r.cargoUnico ? "Un cargo por el total" : "Un cargo por transferencia"],
        ["Fichero", !espera && <span className="mono" key="f">{r.nombreArchivo}</span>],
      ]} />
      <h3 className="seccion-ficha">Movimientos del banco</h3>
      {r.liquidaciones.length === 0 ? <p className="vacio-ficha">Sin movimientos.</p> : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha" aria-label="Movimientos del banco">
            <thead><tr><th>Fecha</th><th>Movimiento</th><th>Operación</th><th className="num">Vencimientos</th><th className="num">Nominal</th><th className="num">Comisiones</th><th className="num">Cargo en cuenta</th></tr></thead>
            <tbody>
              {r.liquidaciones.map((l) => (
                <tr key={l.operacionId}>
                  <td data-titulo="Fecha">{fecha(l.fecha)}</td><td data-titulo="Movimiento">{l.tipo === "Rechazo" ? "Pago rechazado" : "Pago"}</td>
                  <td data-titulo="Operación"><Enlace a={`/pagos/${l.operacionId}`} className="mono entero">{l.operacion}</Enlace></td>
                  <td data-titulo="Vencimientos" className="num">{l.adeudos}</td><td data-titulo="Nominal" className="num">{eur(l.tipo === "Rechazo" ? -l.nominal : l.nominal)}</td>
                  <td data-titulo="Comisiones" className="num">{l.comisiones > 0 && eur(l.comisiones)}</td><td data-titulo="Cargo en cuenta" className="num"><strong>{eur(l.liquido)}</strong></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {r.facturas.length > 0 && (
        <>
          <h3 className="seccion-ficha">Facturas de la entidad</h3>
          <div className="tabla-desplazable">
            <table className="tabla-ficha" aria-label="Facturas de la entidad">
              <thead><tr><th>Fecha</th><th>Factura</th><th className="num">Total</th></tr></thead>
              <tbody>{r.facturas.map((f) => <tr key={f.gastoId}><td data-titulo="Fecha">{fecha(f.fecha)}</td><td data-titulo="Factura"><Enlace a={`/facturas-compra/${f.gastoId}`} className="mono">{f.numero}</Enlace></td><td data-titulo="Total" className="num">{eur(f.total)}</td></tr>)}</tbody>
            </table>
          </div>
        </>
      )}
      {puede ? <div className="rejilla"><Campo etiqueta="Notas" id="fp_notas" ancho={6}><textarea id="fp_notas" rows={2} maxLength={500} value={notas} onChange={(e) => setNotas(e.target.value)} /></Campo></div> : r.notas && <DatosDocumento datos={[["Notas", r.notas]]} />}
    </>
  );

  return (
    <>
      <Ficha titulo={`Remesa de pagos ${r.numero}`} soloLectura={!puede} sigueAbierta onCerrar={onCerrar}
        onGuardar={async () => { tras(await api.put<RemesaPago>(`${RUTA_REMESAS_PAGO}/${id}`, { notas: notas.trim() || null }), "Cambios guardados."); }}
        pestanas={[{ id: "pagos", titulo: "Pagos", contenido: pagos }, { id: "liquidacion", titulo: "Liquidación", contenido: liquidacion }, ...pestanaAprobacion(aprobaciones)]}
        subtitulo={<><strong>{eur(r.total)}</strong>{r.cuenta && <span>· {r.cuenta}</span>}<span>· {nombreFormatoPago(r.formato)}</span><span className={`pill ${s.clase}`}>{s.nombre}</span></>}
        principal={puede && !espera && r.porPagar > 0 ? { texto: "Registrar pago", onHacer: () => setDialogo("pagar") } : undefined}
        acciones={(
          <>
            {gestionaPagos() && !espera && r.situacion !== "Anulada" && <button type="button" className="btn small secondary" onClick={() => probar(descargar())}>Descargar fichero</button>}
            <button type="button" className="btn small secondary" onClick={() => probar(descargarListado(`${RUTA_REMESAS_PAGO}/${id}/pdf`, `remesa-pagos-${r.numero}.pdf`))}>Imprimir</button>
            {puede && preparada && <button type="button" className="btn small secondary" onClick={() => setDialogo("presentar")}>Marcar presentada</button>}
            {puede && enElBanco && r.total > 0 && <button type="button" className="btn small secondary" onClick={() => setDialogo("avisar")}>Avisar a proveedores</button>}
            {puede && (espera || preparada) && <button type="button" className="btn small ghost" onClick={() => setDialogo("cambiar")}>Cambiar ejecución</button>}
            {puede && r.situacion === "Presentada" && <button type="button" className="btn small ghost" onClick={() => probar(enviar("presentar", { quitar: true }, "La remesa vuelve a estar preparada."))}>Deshacer presentación</button>}
            {puede && !movida && !conRechazos && <button type="button" className="btn small ghost peligro" onClick={() => setDialogo("anular")}>Anular</button>}
          </>
        )}
      />
      {dialogo === "pagar" && <PagarRemesa remesa={r} onCerrar={() => setDialogo(null)} onHecho={(x) => tras(x, "Pago registrado.")} />}
      {dialogo === "rechazar" && <RechazarPagos remesa={r} pagos={porRechazar(r, marcadas)} onCerrar={() => setDialogo(null)} onHecho={() => releer("Rechazo registrado.")} />}
      {dialogo === "cambiar" && <CambiarRemesaPago remesa={r} onCerrar={() => setDialogo(null)} onHecho={(x) => tras(x, espera ? "Cambios guardados." : "Fichero actualizado. Descárgalo de nuevo.")} />}
      {dialogo === "avisar" && (
        <AvisarProveedores remesa={r} onCerrar={() => setDialogo(null)} onHecho={(x, enviados, problemas) => { tras(x, enviados === 1 ? "1 aviso enviado." : `${enviados} avisos enviados.`); problemas.forEach((p) => toast(p, "err")); }} />
      )}
      {dialogo === "presentar" && (
        <Modal titulo={`Presentación de la remesa ${r.numero}`} ancho={420} textoGuardar="Marcar presentada" onGuardar={() => enviar("presentar", { fecha: presentacion || null }, "Remesa presentada.")} onCerrar={() => setDialogo(null)}>
          <Campo etiqueta="Fecha de presentación" id="fp_presentacion" ancho={6}><input id="fp_presentacion" type="date" value={presentacion} onChange={(e) => setPresentacion(e.target.value)} /></Campo>
        </Modal>
      )}
      {dialogo === "quitar" && (
        <Confirmacion titulo="Quitar de la remesa" textoAceptar="Quitar" onCancelar={() => setDialogo(null)}
          onAceptar={() => { probar(enviar("quitar", { lineas: marcadas.map((l) => l.id) }, espera ? "Pagos quitados." : "Fichero actualizado. Descárgalo de nuevo.")); }}>
          {marcadas.length === 1 ? "El vencimiento vuelve" : `Los ${marcadas.length} vencimientos vuelven`} a los pagos pendientes{espera ? "" : " y el fichero cambia"}.
        </Confirmacion>
      )}
      {dialogo === "anular" && (
        <DialogoMotivo titulo={`Anular la remesa ${r.numero}`} textoAceptar="Anular" onAceptar={(motivo) => enviar("anular", { motivo }, `Remesa ${r.numero} anulada.`)} onCancelar={() => setDialogo(null)}>
          Sus vencimientos se pueden remesar de nuevo.
        </DialogoMotivo>
      )}
    </>
  );
}
