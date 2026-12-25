import { useState } from "react";
import { api } from "../lib/cliente";
import { fecha } from "../lib/format";
import { useToast } from "../lib/toast";
import { cuantosRegistros, type ComprobacionCadena, type SistemaVerifactu as Sistema } from "../lib/verifactu";
import { DatosDocumento } from "./DocumentoLeido";

/** El programa que genera los registros: la comprobación de la cadena y la declaración responsable de su fabricante (RD 1007/2023, art. 13). */
export function SistemaVerifactu({ sistema: s }: { sistema: Sistema }) {
  const toast = useToast();
  const [cadena, setCadena] = useState<ComprobacionCadena | null>(null);
  const [comprobando, setComprobando] = useState(false);
  async function comprobar() {
    setComprobando(true);
    await api.post<ComprobacionCadena>("/verifactu/cadena", {}).then(setCadena).catch((e: Error) => toast(e.message, "err"));
    setComprobando(false);
  }
  const suscrita = s.completo && !!s.direccion && !!s.suscrita && !!s.lugar;
  return (
    <>
      <section className="tarjeta-lista tarjeta-seccion" aria-label="Cadena de registros">
        <div className="cabecera-tarjeta en-linea"><h2>Cadena de registros</h2><span className="acciones-cabecera"><button type="button" className="btn small" disabled={comprobando} onClick={() => void comprobar()}>{comprobando ? "Comprobando…" : "Comprobar cadena"}</button></span></div>
        {!cadena ? <p className="vacio-ficha">Sin comprobar.</p> : cadena.incorrectos === 0 ? <p className="vacio-ficha">{cuantosRegistros(cadena.registros)}. Cadena correcta.</p> : (
          <>
            <p className="aviso error" role="alert">{cadena.incorrectos} de {cuantosRegistros(cadena.registros)} con incidencias.</p>
            <table className="tabla-ficha" aria-label="Incidencias de la cadena">
              <thead><tr><th className="num">Orden</th><th>Factura</th><th>Incidencia</th></tr></thead>
              <tbody>{cadena.fallos.map((f) => <tr key={f.orden}><td data-titulo="Orden" className="num">{f.orden}</td><td data-titulo="Factura" className="mono">{f.numero}</td><td data-titulo="Incidencia">{f.motivo}</td></tr>)}</tbody>
            </table>
          </>
        )}
      </section>

      <section className="tarjeta-lista tarjeta-seccion" aria-label="Sistema informático de facturación">
        <div className="cabecera-tarjeta"><h2>Sistema informático de facturación</h2></div>
        <div className="cuerpo-tarjeta">
          <DatosDocumento datos={[["Sistema", s.nombre], ["Código", s.codigo], ["Versión", s.version], ["Instalación", <span key="i" className="mono huella">{s.instalacion}</span>], ["Fabricante", s.fabricante], ["NIF del fabricante", s.nif && <span className="mono">{s.nif}</span>]]} />
          {!s.completo && <p className="aviso" role="note">Falta el NIF del fabricante en la configuración del servidor: los registros no se pueden remitir.</p>}
        </div>
      </section>

      <section className="tarjeta-lista tarjeta-seccion" aria-label="Declaración responsable">
        <div className="cabecera-tarjeta"><h2>Declaración responsable</h2></div>
        {suscrita ? <Declaracion s={s} /> : <p className="vacio-ficha">Pendiente de suscribir por el fabricante.</p>}
      </section>
    </>
  );
}

/** El contenido que exige el art. 15 de la Orden HAC/1177/2024, en el orden de sus apartados. */
function Declaracion({ s }: { s: Sistema }) {
  const puntos: [string, string, string][] = [
    ["1.a", "Nombre del sistema informático", s.nombre],
    ["1.b", "Código identificador del sistema informático", s.codigo],
    ["1.c", "Identificador completo de la versión", s.version],
    ["1.d", "Componentes y descripción", "Software de gestión empresarial que se ejecuta en un servidor con .NET y base de datos PostgreSQL y se utiliza desde un navegador. Permite expedir, anular, consultar y exportar facturas, y gestionar ventas, compras, almacén, tesorería, impuestos y contabilidad. Admite varias empresas, con la facturación de cada una separada y con su propia cadena de registros."],
    ["1.e", "Funcionamiento exclusivo como «VERI*FACTU» a efectos del Reglamento", "Sí"],
    ["1.f", "Uso por varios obligados tributarios", "Sí"],
    ["1.g", "Tipos de firma de los registros cuando no se utiliza como «VERI*FACTU»", "No procede: el sistema solo cumple el Reglamento como «VERI*FACTU». Los registros se consideran firmados al remitirse a la Agencia Tributaria con un certificado electrónico cualificado."],
    ["1.h", "Razón social de la entidad productora", s.fabricante],
    ["1.i", "Número de identificación fiscal (NIF) de la entidad productora", s.nif ?? ""],
    ["1.j", "Dirección postal de la entidad productora", s.direccion ?? ""],
    ["1.k", "Cumplimiento", "La entidad productora hace constar que el sistema informático, en la versión indicada, cumple con lo dispuesto en el artículo 29.2.j) de la Ley 58/2003, de 17 de diciembre, General Tributaria, en el Reglamento aprobado por el Real Decreto 1007/2023, de 5 de diciembre, en la Orden HAC/1177/2024, de 17 de octubre, y en la sede electrónica de la Agencia Estatal de Administración Tributaria para todo aquello que complete las especificaciones de dicha orden."],
    ["1.l", "Fecha y lugar", `${fecha(s.suscrita)}, ${s.lugar ?? ""}`],
    ["2.a", "Otras formas de contacto", [s.telefono, s.correo].filter(Boolean).join(" · ")],
    ["2.b", "Dirección de internet", s.web ?? ""],
  ];
  return <dl className="declaracion-responsable">{puntos.filter(([, , v]) => v).map(([n, t, v]) => <div key={n}><dt><span className="mono">{n}</span> {t}</dt><dd>{v}</dd></div>)}</dl>;
}
