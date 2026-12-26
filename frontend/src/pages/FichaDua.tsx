import { useCallback, useEffect, useMemo, useState, type ReactNode } from "react";
import { Adjuntos } from "../components/Adjuntos";
import { AvisoAprobacion, pestanaAprobacion } from "../components/Aprobacion";
import { useMaestrosCompra } from "../components/CabeceraCompra";
import { CamposDua, FacturasImportadas, ImportesDuaLeidos, SituacionDeDua, useFacturasDeDua } from "../components/DatosDua";
import { DialogoMotivo } from "../components/DialogoMotivo";
import { DatosDocumento } from "../components/DocumentoLeido";
import { DocumentosEnlazados, Enlace } from "../components/Enlace";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { useCuentasDeCompra } from "../components/LineasFacturaCompra";
import { AsientoDocumento } from "../components/AsientoDocumento";
import { PagoFacturaCompra, usePagosDeFactura } from "../components/PagoFacturaCompra";
import { useAprobaciones } from "../lib/aprobaciones";
import { api } from "../lib/cliente";
import { textoCentro } from "../lib/centrosCoste";
import { cuerpoAdjuntoFactura, TIPOS_ADJUNTO_FACTURA, type AdjuntoFactura, type FacturaCompraAbierta, type FacturaCompraPrevista } from "../lib/facturasCompra";
import { fecha, fechaHora } from "../lib/format";
import { CLASES_DUA, cuerpoDua, duaPorCalcular, faltaEnDua, formularioDeDua, PAGOS_DUA, situacionDeDua, type FormularioDua } from "../lib/importaciones";
import { useImpuestos } from "../lib/impuestos";
import { usePrevisto } from "../lib/previsto";
import { useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";

interface Props { id: string; onCerrar: () => void; /** Ha cambiado sin cerrarse: la lista se refresca. */ onCambio: () => void }

/** Una declaración aduanera: qué se ha importado, cuánto ha liquidado la aduana, quién lo ha pagado y su asiento. */
export function FichaDua({ id, onCerrar, onCambio }: Props) {
  const [abierta, setAbierta] = useState<FacturaCompraAbierta | null>(null);
  const [error, setError] = useState("");
  const leer = useCallback(() => api.get<FacturaCompraAbierta>(`/compras/facturas/${id}`), [id]);
  useEffect(() => {
    let vigente = true;
    leer().then((a) => vigente && setAbierta(a)).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [leer]);
  if (!abierta?.factura.dua) {
    const espera = error || abierta ? <p className="aviso error" role="alert">{error || "El documento no es una declaración de importación."}</p> : <p className="vacio-ficha">Cargando…</p>;
    return <Ficha titulo="Declaración de importación" pestanas={[{ id: "declaracion", titulo: "Declaración", contenido: espera }]} onGuardar={() => undefined} onCerrar={onCerrar} soloLectura />;
  }
  return (
    <Abierta abierta={abierta} onCerrar={onCerrar} onAdjuntos={(adjuntos) => { setAbierta((x) => x && { ...x, adjuntos }); onCambio(); }}
      onCambio={async () => { setAbierta(await leer()); onCambio(); }} />
  );
}

const escrito = (form: FormularioDua) => JSON.stringify(cuerpoDua(form));

function Abierta({ abierta: a, onCerrar, onCambio, onAdjuntos }: { abierta: FacturaCompraAbierta; onCerrar: () => void; onCambio: () => Promise<void>; onAdjuntos: (adjuntos: AdjuntoFactura[]) => void }) {
  const f = a.factura;
  const d = f.dua!;
  const toast = useToast();
  const ir = useIr();
  const puede = sesion.tienePermiso("gasto.gestionar");
  const edita = puede && f.estado !== "Anulado";
  const liquidaciones = a.liquidaciones ?? [];
  const posteriores = (a.declaraciones ?? []).filter((x) => x.estado !== "Anulado");
  const directo = d.pago === "Aduana";
  const { pagos, leer: leerPagos } = usePagosDeFactura(f.id, a);
  /** La ha facturado el representante o se ha pagado: sus importes no cambian. */
  const fijo = liquidaciones.length > 0 || (pagos?.pagado ?? 0) !== 0;
  const maestros = useMaestrosCompra(true);
  const { impuestos, general } = useImpuestos(true);
  const plan = useCuentasDeCompra(true);
  const aprobaciones = useAprobaciones("Gasto", f.id, a);
  const [form, setForm] = useState<FormularioDua>(() => formularioDeDua(f));
  const [anulando, setAnulando] = useState(false);
  const { inicio, empezar, cambiar } = useFacturasDeDua(setForm, general);
  useEffect(() => {
    setForm(formularioDeDua(f));
    if (edita && !fijo) void empezar(d.facturas.map((x) => x.facturaId)).catch(() => undefined);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [f, edita, fijo]);

  const igual = useMemo(() => escrito(formularioDeDua(f)), [f]);
  const cambiada = edita && escrito(form) !== igual;
  const previsto = usePrevisto<FacturaCompraPrevista>("/compras/facturas/calcular", cambiada && !fijo ? duaPorCalcular(form, f.id) : null, (p) => Array.isArray(p?.factura?.desglose));
  async function guardar() {
    const falta = faltaEnDua(form);
    if (falta) throw new ErrorFicha(falta, "declaracion");
    await api.put(`/compras/facturas/${f.id}`, cuerpoDua(form));
    toast("Declaración guardada.", "ok");
    await onCambio();
  }

  const situacion = situacionDeDua(f, liquidaciones, pagos?.pendiente ?? null);
  const centro = maestros.centros.find((c) => c.id === f.lineas.find((l) => l.centroCosteId)?.centroCosteId);
  const datos: [string, ReactNode][] = [
    ["Tipo de documento", CLASES_DUA[d.clase].nombre], [d.clase === "Complementaria" ? "Nº de liquidación" : "Nº de referencia (MRN)", <span key="n" className="mono">{f.numeroFacturaProveedor}</span>],
    [d.clase === "Complementaria" ? "Fecha de la liquidación" : "Fecha de admisión", f.fechaFactura && fecha(f.fechaFactura)], ["Aduana", d.aduana], ["Fecha de registro", fecha(f.fecha)], ["Pago a la aduana", PAGOS_DUA[d.pago]],
    ["Representante aduanero", !directo && (f.proveedorId ? <Enlace a={`/proveedores/${f.proveedorId}`}>{f.proveedorTexto}</Enlace> : f.proveedorTexto)], ["Ingreso del IVA", d.diferido ? "Diferido al modelo 303" : "En la aduana"],
    ["Forma de pago", directo && a.formaPago.nombre], ["Centro de coste", centro && textoCentro(centro)],
    [d.clase === "Rectificacion" ? "Declaración rectificada" : "Declaración de origen", d.anterior && <>{d.anterior.duaId ? <Enlace a={`/importaciones/${d.anterior.duaId}`} className="mono entero">{d.anterior.numero}</Enlace> : <span className="mono entero">{d.anterior.numero}</span>}{d.anterior.fecha && ` del ${fecha(d.anterior.fecha)}`}</>],
  ];
  const relacionados: [string, ReactNode][] = [
    [liquidaciones.length === 1 ? "Factura del representante" : "Facturas del representante", liquidaciones.length > 0 && <DocumentosEnlazados documentos={liquidaciones} base="/facturas-compra" />],
    ["Declaraciones posteriores", !!a.declaraciones?.length && a.declaraciones.map((x) => <span key={x.id}><Enlace a={`/importaciones/${x.id}`} className="mono entero">{x.estado === "Anulado" ? <s>{x.numero}</s> : x.numero}</Enlace> {CLASES_DUA[x.clase].nombre} </span>)],
  ];
  const conPago = directo && d.liquidado !== 0;
  return (
    <>
      <Ficha titulo={`${CLASES_DUA[d.clase].titulo} ${f.numeroCompleto ?? ""}`.trim()} sigueAbierta soloLectura={!edita} onCerrar={onCerrar} onGuardar={async () => { if (edita) await guardar(); }}
        subtitulo={<><span className="mono">{f.numeroFacturaProveedor}</span><span>· {fecha(f.fechaFactura ?? f.fecha)}</span>{situacion && <SituacionDeDua situacion={situacion} />}</>}
        acciones={
          <>
            {edita && posteriores.length === 0 && liquidaciones.length === 0 && <button type="button" className="btn small terciario peligro" onClick={() => setAnulando(true)}>Anular</button>}
            {ir && puede && f.estado === "Registrado" && d.clase === "Importacion" && (
              <>
                <button type="button" className="btn small secondary" onClick={() => ir(`/importaciones/nuevo?complementa=${f.id}`)}>Liquidación complementaria</button>
                <button type="button" className="btn small secondary" onClick={() => ir(`/importaciones/nuevo?rectifica=${f.id}`)}>Rectificar</button>
              </>
            )}
            {ir && puede && situacion === "PorLiquidar" && f.proveedorId && <button type="button" className="btn small secondary" onClick={() => ir(`/facturas-compra/nuevo?proveedor=${f.proveedorId}`)}>Factura del representante</button>}
          </>
        }
        pestanas={[
          {
            id: "declaracion", titulo: "Declaración",
            contenido: (
              <>
                {f.estado === "Anulado" && <p className="aviso error" role="note"><span>Anulada{f.anuladoEn && ` el ${fechaHora(f.anuladoEn)}`}{f.anuladoPor && ` por ${f.anuladoPor}`}{f.motivoAnulacion && `: ${f.motivoAnulacion}`}.</span></p>}
                {f.estado === "PendienteAprobacion" && <AvisoAprobacion solicitudes={aprobaciones} onResuelta={() => void onCambio()}>Pendiente de aprobación: no se paga ni se contabiliza hasta que se aprueba.</AvisoAprobacion>}
                {edita && !fijo ? (
                  <>
                    <DatosDocumento datos={relacionados} />
                    <CamposDua form={form} setForm={setForm} inicio={inicio} onFacturas={cambiar} impuestos={impuestos} centros={maestros.centros} formasPago={maestros.formasPago} plan={plan}
                      prevista={cambiada ? previsto.prevista?.factura ?? f : f} alDia={!cambiada || previsto.alDia} registrada />
                    {previsto.error && <p className="aviso error" role="alert">{previsto.error}</p>}
                    {cambiada && previsto.alDia && previsto.prevista?.avisos.map((x) => <p key={x} className="aviso" role="note">{x}</p>)}
                  </>
                ) : (
                  <>
                    <DatosDocumento datos={[...datos, ...relacionados]} />
                    <FacturasImportadas facturas={d.facturas} />
                    <ImportesDuaLeidos factura={f} impuestos={impuestos} plan={plan} />
                  </>
                )}
              </>
            ),
          },
          ...(conPago ? [{ id: "pagos", titulo: "Vencimientos y pagos", contenido: <PagoFacturaCompra factura={f} pagos={pagos} medio={maestros.formasPago.find((x) => x.id === f.formaPagoId)?.medio} onCambio={() => { leerPagos(); void onCambio(); }} /> }] : []),
          { id: "contabilidad", titulo: "Contabilidad", contenido: <AsientoDocumento ruta={`/compras/facturas/${f.id}/asiento`} version={a} etiqueta="Asiento de la factura" /> },
          {
            id: "documentos", titulo: "Documentos",
            contenido: (
              <Adjuntos adjuntos={a.adjuntos} puede={puede} tipos={TIPOS_ADJUNTO_FACTURA} nombre="Documentos adjuntos" textoAnadir="Adjuntar documento" vacio="Sin documentos." ruta={(x) => `/compras/facturas/${f.id}/adjuntos/${x}`}
                subir={async (x) => onAdjuntos(await api.post<AdjuntoFactura[]>(`/compras/facturas/${f.id}/adjuntos`, await cuerpoAdjuntoFactura(x)))} quitar={async (x) => onAdjuntos(await api.del<AdjuntoFactura[]>(`/compras/facturas/${f.id}/adjuntos/${x}`))} />
            ),
          },
          ...pestanaAprobacion(aprobaciones),
          {
            id: "notas", titulo: "Notas",
            contenido: (
              <>
                {edita ? <div className="rejilla"><Campo etiqueta="Notas internas" id="dua_notas" ancho={6}><textarea id="dua_notas" rows={5} value={form.notasInternas} onChange={(e) => setForm({ ...form, notasInternas: e.target.value })} /></Campo></div>
                  : f.notasInternas ? <p className="observaciones-documento">{f.notasInternas}</p> : <p className="vacio-ficha">Sin notas.</p>}
                {f.registradoPor && <DatosDocumento datos={[["Registrada por", `${f.registradoPor}${f.creadoEn ? `, ${fechaHora(f.creadoEn)}` : ""}`]]} />}
              </>
            ),
          },
        ]} />
      {anulando && (
        <DialogoMotivo titulo={`Anular ${f.numeroCompleto}`} textoAceptar="Anular" onCancelar={() => setAnulando(false)}
          onAceptar={async (motivo) => { await api.post(`/compras/facturas/${f.id}/anular`, { motivo }); setAnulando(false); toast("Declaración anulada.", "ok"); await onCambio(); }}>
          Se revierte su asiento{d.facturas.length > 0 && " y sus facturas vuelven a quedar pendientes de DUA"}. La declaración conserva su número de registro.
        </DialogoMotivo>
      )}
    </>
  );
}
