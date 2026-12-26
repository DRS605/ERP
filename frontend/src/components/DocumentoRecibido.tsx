import { useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { NOMBRES_FORMATO, type FacturaLeida, type Recibida } from "../lib/facturasRecibidas";
import { cantidad, fecha, tantoPorCiento } from "../lib/format";
import { descargarListado } from "../lib/listadoTerceros";
import { dineroEn } from "../lib/moneda";
import { nombreDePais } from "../lib/paises";
import { useToast } from "../lib/toast";
import { DatosDocumento } from "./DocumentoLeido";
import { TotalDocumento } from "./TotalDocumento";

const sePinta = (tipo: string) => tipo === "application/pdf" || /^image\/(png|jpeg|webp)$/.test(tipo);

/** El documento que envió el proveedor, para tenerlo a la vista: el PDF, la foto o los datos de la factura electrónica. */
export function DocumentoRecibido({ recibida: r }: { recibida: Recibida }) {
  const toast = useToast();
  const base = `/recepcion/facturas/${r.id}`;
  const ficheros = useMemo(() => [
    { nombre: r.nombreArchivo, tipo: r.tipoContenido, ruta: `${base}/documento`, principal: true },
    ...(r.archivos ?? []).map((a) => ({ nombre: a.nombre, tipo: a.tipo, ruta: `${base}/archivos/${a.id}`, principal: false })),
  ], [base, r.nombreArchivo, r.tipoContenido, r.archivos]);
  // De una factura electrónica que viene con su PDF, el PDF.
  const [ruta, setRuta] = useState(() => (ficheros.find((f) => sePinta(f.tipo)) ?? ficheros[0]).ruta);
  const elegido = ficheros.find((f) => f.ruta === ruta) ?? ficheros[0];
  return (
    <div className="documento-recibido">
      <div className="documento-recibido-cabecera">
        {ficheros.length > 1 ? (
          <div className="segmentado" role="group" aria-label="Archivos recibidos">
            {ficheros.map((f) => <button key={f.ruta} type="button" title={f.nombre} className={f.ruta === elegido.ruta ? "activo" : ""} aria-pressed={f.ruta === elegido.ruta} onClick={() => setRuta(f.ruta)}>{f.nombre}</button>)}
          </div>
        ) : <strong className="una-linea" title={elegido.nombre}>{elegido.nombre}</strong>}
        <button type="button" className="btn small ghost" onClick={() => descargarListado(elegido.ruta, elegido.nombre).catch((e: Error) => toast(e.message, "err"))}>Descargar</button>
      </div>
      {sePinta(elegido.tipo) ? <Original key={elegido.ruta} {...elegido} /> : elegido.principal && r.leida && r.leida.formato !== "Ninguno" ? <FacturaElectronica leida={r.leida} /> : <p className="vacio-ficha">Sin vista previa.</p>}
    </div>
  );
}

function Original({ nombre, tipo, ruta }: { nombre: string; tipo: string; ruta: string }) {
  const [url, setUrl] = useState<string | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    let creada: string | null = null;
    let vigente = true;
    api.archivo(ruta).then((b) => {
      if (!vigente) return;
      creada = URL.createObjectURL(new Blob([b], { type: tipo }));
      setUrl(creada);
    }).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; if (creada) URL.revokeObjectURL(creada); };
  }, [ruta, tipo]);
  if (error) return <p className="aviso error" role="alert">{error}</p>;
  if (!url) return <p className="muted">Cargando…</p>;
  return tipo === "application/pdf" ? <iframe src={`${url}#view=FitH`} title={nombre} /> : <a href={url} target="_blank" rel="noreferrer"><img src={url} alt={nombre} /></a>;
}

/** Los datos de una factura electrónica, como en una factura. */
function FacturaElectronica({ leida: f }: { leida: FacturaLeida }) {
  const { dinero, unitario } = dineroEn(f.divisa);
  return (
    <div className="factura-electronica">
      <DatosDocumento datos={[
        ["Formato", NOMBRES_FORMATO[f.formato]], ["Expedidor", f.nombre], ["NIF", f.nif], ["Domicilio", domicilio(f)], [f.rectificativa ? "Factura rectificativa" : "Factura", f.numero], ["Fecha de expedición", f.fecha && fecha(f.fecha)],
        ["Fecha de operación", f.fechaOperacion && f.fechaOperacion !== f.fecha && fecha(f.fechaOperacion)], ["Factura rectificada", f.rectifica?.numero], ["Motivo", f.rectifica?.motivo], ["Destinatario", f.nifDestinatario],
        ["Pedido", f.pedidos.join(", ")], ["Albarán", f.albaranes.join(", ")],
      ]} />
      <table className="tabla-ficha" aria-label="Líneas de la factura electrónica">
        <thead><tr><th>Descripción</th><th className="num">Cantidad</th><th className="num">Precio</th><th className="num">Importe</th></tr></thead>
        <tbody>
          {f.lineas.map((l, i) => (
            <tr key={i}>
              <td data-titulo="Descripción"><div>{l.descripcion}{l.referencia && <span className="dato-menor mono">{l.referencia}</span>}</div></td>
              <td data-titulo="Cantidad" className="num">{cantidad(l.cantidad)}</td>
              <td data-titulo="Precio" className="num">{unitario(l.precio)}{l.descuento !== 0 && <span className="dato-menor">Dto. {tantoPorCiento(l.descuento)}</span>}</td>
              <td data-titulo="Importe" className="num">{dinero(l.importe)}</td>
            </tr>
          ))}
        </tbody>
      </table>
      <div className="totales-documento">
        {f.base !== null && <TotalDocumento etiqueta="Base imponible" valor={dinero(f.base)} />}
        {f.impuestos.length === 1 && f.impuestos[0].porcentaje === 0 ? null : f.impuestos.map((i) => <TotalDocumento key={`${i.porcentaje}${i.exencion ?? ""}`} etiqueta={`${tantoPorCiento(i.porcentaje)} de ${dinero(i.base)}`} valor={dinero(i.cuota + i.recargo)} />)}
        {!!f.retencion && <TotalDocumento etiqueta="Retención" valor={dinero(-f.retencion)} />}
        {f.total !== null && <TotalDocumento etiqueta="Total" valor={dinero(f.total)} fuerte />}
      </div>
      {f.vencimientos.length > 0 && <DatosDocumento datos={[["Vencimientos", f.vencimientos.map((v) => `${fecha(v.fecha)}: ${dinero(v.importe)}`).join(" · ")], ["Cuenta de pago", f.iban ?? f.vencimientos.find((v) => v.iban)?.iban]]} />}
    </div>
  );
}
const domicilio = (f: FacturaLeida) => f.domicilio && [f.domicilio.calle, [f.domicilio.codigoPostal, f.domicilio.poblacion].filter(Boolean).join(" "), f.domicilio.provincia, f.domicilio.pais && f.domicilio.pais !== "ES" ? nombreDePais(f.domicilio.pais) : null].filter(Boolean).join(", ");
