import { useCallback, useEffect, useState } from "react";
import { Confirmacion } from "../components/BajaTercero";
import { DatosDocumento } from "../components/DocumentoLeido";
import { Enlace } from "../components/Enlace";
import { Ficha } from "../components/Ficha";
import { SubsanarRegistro } from "../components/SubsanarRegistro";
import { api } from "../lib/cliente";
import { fecha, fechaHora, tantoPorCiento } from "../lib/format";
import { descargarListado } from "../lib/listadoTerceros";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { estadoRemision, euros, nombreEntorno, nombreImpuestoAeat, nombreRegistro, type Declaracion, type RegistroDetalle } from "../lib/verifactu";

function Desglose({ declaracion: d }: { declaracion: Declaracion }) {
  return (
    <>
      <DatosDocumento datos={[["Descripción", d.descripcion], ["Destinatario", d.destinatario], ["Identificación", d.identificacion && <><span className="mono">{d.identificacion}</span>{d.noCensado && " · no censado"}</>]]} />
      <div className="tabla-desplazable">
        <table className="tabla-ficha" aria-label="Desglose">
          <thead><tr><th>Impuesto</th><th>Clave de régimen</th><th>Calificación</th><th className="num">Base</th><th className="num">Tipo</th><th className="num">Cuota</th><th className="num">Recargo</th></tr></thead>
          <tbody>
            {d.desglose.map((x, i) => (
              <tr key={i}>
                <td data-titulo="Impuesto">{nombreImpuestoAeat(x.impuesto)}</td><td data-titulo="Clave de régimen">{x.claveRegimen}</td><td data-titulo="Calificación">{x.calificacion}</td>
                <td data-titulo="Base" className="num">{euros(x.base)}</td><td data-titulo="Tipo" className="num">{x.tipo === null ? "" : tantoPorCiento(x.tipo)}</td>
                <td data-titulo="Cuota" className="num">{euros(x.cuota)}</td><td data-titulo="Recargo" className="num">{euros(x.cuotaRecargo)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </>
  );
}

/** Un registro de facturación: lo que declara, la respuesta de la AEAT y su puesto en la cadena. Lo aceptado o rechazado se corrige con otro registro. */
export function FichaRegistroVerifactu({ id, onCerrar, onCambio, onAbrir }: { id: string; onCerrar: () => void; onCambio: () => void; onAbrir: (id: string) => void }) {
  const toast = useToast();
  const [detalle, setDetalle] = useState<RegistroDetalle | null>(null);
  const [error, setError] = useState("");
  const [dialogo, setDialogo] = useState<"subsanar" | "revisar" | null>(null);
  const cargar = useCallback(() => { api.get<RegistroDetalle>(`/verifactu/registros/${id}`).then(setDetalle).catch((e: Error) => setError(e.message)); }, [id]);
  useEffect(cargar, [cargar]);

  if (!detalle) {
    return <Ficha titulo="Registro de facturación" soloLectura onGuardar={() => undefined} onCerrar={onCerrar} pestanas={[{ id: "registro", titulo: "Registro", contenido: error ? <p className="aviso error" role="alert">{error}</p> : <p className="vacio-ficha">Cargando…</p> }]} />;
  }
  const { registro: r, declarado } = detalle;
  const estado = estadoRemision(r.estado);
  const puede = sesion.tienePermiso("factura.emitir");
  const huella = (h: string | null) => h && <span className="mono huella">{h}</span>;
  return (
    <>
      <Ficha titulo={`Registro ${r.orden} · ${r.numero}`} soloLectura onGuardar={() => undefined} onCerrar={onCerrar}
        subtitulo={<><span>{nombreRegistro(r)}</span><span className={`pill ${estado.clase}`}>{estado.nombre}</span>{r.entorno === "Pruebas" && <span className="pill">Pruebas</span>}</>}
        acciones={
          <>
            <button type="button" className="btn small terciario" onClick={() => void descargarListado(`/verifactu/registros/${r.id}/xml`, `registro-${r.orden}.xml`).catch((e: Error) => toast(e.message, "err"))}>Descargar XML</button>
            {puede && r.requiereAtencion && r.estado === "AceptadoConErrores" && <button type="button" className="btn small secondary" onClick={() => setDialogo("revisar")}>Marcar como revisado</button>}
          </>
        }
        principal={puede && detalle.corregible ? { texto: r.clase === "Alta" ? "Subsanar" : "Repetir anulación", onHacer: () => setDialogo("subsanar") } : undefined}
        pestanas={[
          {
            id: "registro", titulo: "Registro",
            contenido: (
              <>
                {r.descripcionError && <p className={`aviso${r.estado === "Rechazado" ? " error" : ""}`} role="note"><span>{r.codigoError && <strong>{r.codigoError} · </strong>}{r.descripcionError}</span></p>}
                <DatosDocumento datos={[
                  ["Factura", <Enlace key="f" a={`/facturas/${r.facturaId}`} className="mono">{r.numero}</Enlace>], ["Fecha de expedición", fecha(r.fecha)], ["Cliente", r.cliente], ["Tipo de factura", r.tipoFactura],
                  ["Cuota total", euros(r.cuota)], ["Importe total", euros(r.importe)], ["Generado", fechaHora(r.generadoEn)], ["Entorno", nombreEntorno(r.entorno)],
                  ["Respuesta de la AEAT", r.contestadoEn && fechaHora(r.contestadoEn)], ["CSV", detalle.csv && <span className="mono">{detalle.csv}</span>],
                  ["Envíos", r.intentos > 1 ? String(r.intentos) : null], ["Revisado", r.revisadoEn && `${fechaHora(r.revisadoEn)}${r.revisadoPor ? ` · ${r.revisadoPor}` : ""}`],
                ]} />
              </>
            ),
          },
          ...(declarado ? [{ id: "declaracion", titulo: "Declaración", contenido: <Desglose declaracion={declarado} /> }] : []),
          {
            id: "cadena", titulo: "Encadenamiento",
            contenido: (
              <>
                {!detalle.huellaCorrecta && <p className="aviso error" role="alert">La huella no corresponde a los datos del registro.</p>}
                <DatosDocumento datos={[["Número de orden", String(r.orden)], ["Huella", huella(detalle.huella)], ["Registro anterior", detalle.numeroAnterior ?? "Primer registro"], ["Huella anterior", huella(detalle.huellaAnterior)]]} />
              </>
            ),
          },
        ]} />
      {dialogo === "subsanar" && (
        <SubsanarRegistro detalle={detalle} onCerrar={() => setDialogo(null)} onHecho={(nuevo) => { setDialogo(null); toast("Registro generado, pendiente de remitir.", "ok"); onCambio(); onAbrir(nuevo); }} />
      )}
      {dialogo === "revisar" && (
        <Confirmacion titulo="Marcar como revisado" textoAceptar="Marcar como revisado" onCancelar={() => setDialogo(null)} onAceptar={async () => {
          await api.post(`/verifactu/registros/${r.id}/revisado`, {});
          toast("Registro revisado.", "ok");
          setDialogo(null);
          cargar();
          onCambio();
        }}>El registro queda aceptado con errores en la AEAT y deja de constar como pendiente de corrección.</Confirmacion>
      )}
    </>
  );
}
