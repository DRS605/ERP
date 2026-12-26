import { useCallback, useEffect, useState, type ReactNode } from "react";
import { EstadoSolicitud, FirmasDeSolicitud, useFirma } from "../components/Aprobacion";
import { Confirmacion } from "../components/BajaTercero";
import { DatosDocumento } from "../components/DocumentoLeido";
import { Enlace } from "../components/Enlace";
import { Ficha } from "../components/Ficha";
import { TotalesPrevistos } from "../components/TotalesPrevistos";
import { rutaDelDocumento, type FacturaPorAprobar, type SolicitudAprobacion } from "../lib/aprobaciones";
import { api } from "../lib/cliente";
import { cantidad, eur, fecha, fechaHora, tantoPorCiento } from "../lib/format";
import { ContextoMoneda, dineroEn, monedaDe } from "../lib/moneda";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";

interface Props { id: string; onCerrar: () => void; /** Ha cambiado sin cerrarse: la lista se refresca. */ onCambio: () => void }

/** Una solicitud de aprobación: qué documento es, por cuánto, quién lo pide y qué firmas lleva. */
export function FichaSolicitudAprobacion({ id, onCerrar, onCambio }: Props) {
  const toast = useToast();
  const [s, setS] = useState<SolicitudAprobacion | null>(null);
  const [factura, setFactura] = useState<FacturaPorAprobar | null>(null);
  const [error, setError] = useState("");
  const [descartando, setDescartando] = useState(false);
  const leer = useCallback(() => api.get<SolicitudAprobacion>(`/aprobaciones/solicitudes/${id}`), [id]);
  useEffect(() => {
    let vigente = true;
    leer().then((x) => vigente && setS(x)).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [leer]);
  const esFactura = s?.tipoDocumento === "Factura";
  useEffect(() => {
    if (!esFactura) return;
    let vigente = true;
    api.get<FacturaPorAprobar>(`/aprobaciones/solicitudes/${id}/factura`).then((f) => vigente && setFactura(f)).catch(() => vigente && setFactura(null));
    return () => { vigente = false; };
  }, [esFactura, id, s]);
  const cambiada = (x: SolicitudAprobacion) => { setS(x); onCambio(); };
  const { puede, abrirAprobar, abrirRechazar, dialogos } = useFirma(s ?? undefined, cambiada);

  if (!s) {
    const espera = error ? <p className="aviso error" role="alert">{error}</p> : <p className="vacio-ficha">Cargando…</p>;
    return <Ficha titulo="Solicitud de aprobación" pestanas={[{ id: "solicitud", titulo: "Solicitud", contenido: espera }]} onGuardar={() => undefined} onCerrar={onCerrar} soloLectura />;
  }
  const seguir = async (accion: "reintentar" | "descartar") => {
    setDescartando(false);
    try {
      const x = await api.post<SolicitudAprobacion>(`/aprobaciones/solicitudes/${s.id}/${accion}`);
      cambiada(x);
      if (!x.incidencia) toast(accion === "reintentar" ? "Documento actualizado." : "Documento descartado.", "ok");
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se ha podido.", "err");
    }
  };
  const ruta = factura?.facturaId ? `/facturas/${factura.facturaId}` : rutaDelDocumento(s);
  const datos: [string, ReactNode][] = [
    ["Documento", s.tipoNombre], ["Referencia", ruta ? <Enlace a={ruta}>{s.referencia}</Enlace> : s.referencia], [s.tipoDocumento === "Pedido" ? "Base imponible" : "Total", eur(s.importe)], ["Centro de coste", s.centroCoste],
    ["Solicitada por", s.solicitanteNombre], ["Fecha de la solicitud", fechaHora(s.creadoEn)], ["Resuelta", s.resueltaEn && fechaHora(s.resueltaEn)], ["Motivo", s.motivo],
  ];
  return (
    <>
      <Ficha titulo={`${s.tipoNombre} · ${s.referencia}`} soloLectura onCerrar={onCerrar} onGuardar={() => undefined} principal={puede ? { texto: "Aprobar", onHacer: abrirAprobar } : undefined}
        subtitulo={<><span>{eur(s.importe)}</span><EstadoSolicitud solicitud={s} /></>}
        acciones={puede ? <button type="button" className="btn small secondary" onClick={abrirRechazar}>Rechazar</button> : undefined}
        pestanas={[{
          id: "solicitud", titulo: "Solicitud",
          contenido: (
            <>
              {s.incidencia && (
                <div className="aviso error con-acciones" role="alert">
                  <span>{s.incidencia}</span>
                  {sesion.tienePermiso("aprobacion.aprobar") && (
                    <span className="acciones-aviso">
                      <button type="button" className="btn small" onClick={() => void seguir("reintentar")}>Reintentar</button>
                      <button type="button" className="btn small secondary" onClick={() => setDescartando(true)}>Descartar</button>
                    </span>
                  )}
                </div>
              )}
              <DatosDocumento datos={datos} />
              <h3 className="seccion-ficha">Firmas</h3>
              <FirmasDeSolicitud solicitud={s} />
              {factura && <Factura factura={factura} />}
            </>
          ),
        }]} />
      {dialogos}
      {descartando && <Confirmacion titulo={`Descartar ${s.referencia}`} textoAceptar="Descartar" onAceptar={() => seguir("descartar")} onCancelar={() => setDescartando(false)}>El documento aprobado no seguirá adelante.</Confirmacion>}
    </>
  );
}

/** La factura de venta como quedaría: hasta que se aprueba no existe en ningún otro sitio. */
function Factura({ factura: f }: { factura: FacturaPorAprobar }) {
  const { dinero, unitario } = dineroEn(f.divisa);
  const conDescuento = f.lineas.some((l) => l.porcentajeDescuento !== 0);
  return (
    <ContextoMoneda.Provider value={monedaDe(f.prevista ?? { divisa: f.divisa })}>
      <h3 className="seccion-ficha">Factura</h3>
      {f.impedimento && f.estado === "Pendiente" && <p className="aviso error" role="alert">{f.impedimento}</p>}
      <DatosDocumento datos={[
        ["Cliente", <Enlace key="c" a={`/clientes/${f.clienteId}`}>{f.cliente}</Enlace>], ["Fecha de emisión", f.fechaEmision && fecha(f.fechaEmision)], ["Forma de pago", f.prevista?.formaPago], ["Referencia", f.referencia],
        ["Observaciones", f.observaciones], ["Notas internas", f.notasInternas],
      ]} />
      <table className="tabla-ficha">
        <thead><tr><th>Descripción</th><th className="num">Cantidad</th><th className="num">Precio</th>{conDescuento && <th className="num">Descuento</th>}<th className="num">Importe</th></tr></thead>
        <tbody>
          {f.lineas.map((l, i) => (
            <tr key={i}>
              <td data-titulo="Descripción">{l.descripcion}</td>
              <td data-titulo="Cantidad" className="num">{cantidad(l.cantidad)}</td>
              <td data-titulo="Precio" className="num">{unitario(l.precioUnitario)}</td>
              {conDescuento && <td data-titulo="Descuento" className="num">{l.porcentajeDescuento !== 0 && tantoPorCiento(l.porcentajeDescuento)}</td>}
              <td data-titulo="Importe" className="num">{dinero(l.importe)}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {f.prevista && <TotalesPrevistos previa={f.prevista} alDia error="" />}
    </ContextoMoneda.Provider>
  );
}
