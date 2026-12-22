import { Fragment, useId } from "react";
import { sesion } from "../lib/sesion";
import { Campo } from "./Ficha";
import { SelectorCentroCoste } from "./CentroCoste";
import {
  describirCuenta, elegiblesPara, excepcionesHeredadas, existenciasPorClase, filaExcepcion, USOS_CUENTA, variacionDe,
  type EstadoCuentasContables, type FilaCuentaContable, type UsoContable,
} from "../lib/cuentasContables";

const PARA = { cliente: "Todos los clientes", proveedor: "Todos los proveedores", almacen: "" };
const SIN_CUENTA: Record<string, string> = {
  Ventas: "La de las reglas de contabilización o la general (705)",
  Compras: "La del proveedor, la de las reglas o la general (629)",
  Consumo: "Ninguna: lo consumido se queda en la variación de existencias",
};

/**
 * Cuentas contables de un artículo o familia: una por operación, sus excepciones por tipo de tercero y las que hereda. Con la
 * clase del artículo dice qué cuenta de existencias le toca si nadie le pone una. Debajo, su centro de coste por defecto.
 */
export function CuentasContables({ estado, clase }: { estado: EstadoCuentasContables; clase?: string }) {
  const { filas, setFilas, heredadas, plan, tipos, puede } = estado;
  const lista = useId();
  const empresa = sesion.empresa?.razonSocial ?? "esta empresa";

  const cambiar = (clave: string, cambio: Partial<FilaCuentaContable>) => setFilas((fs) => fs.map((f) => (f.clave === clave ? { ...f, ...cambio } : f)));
  const quitar = (clave: string) => setFilas((fs) => fs.filter((f) => f.clave !== clave));
  function anadir(uso: UsoContable) {
    setFilas((fs) => {
      const ultima = fs.map((f) => f.uso).lastIndexOf(uso.valor);
      return [...fs.slice(0, ultima + 1), filaExcepcion(uso.valor), ...fs.slice(ultima + 1)];
    });
  }

  const conNombre = (cuenta: string) => `${cuenta} ${describirCuenta(cuenta, plan)?.nombre ?? ""}`.trim();
  const deExistencias = filas.find((f) => f.uso === "Existencias")?.cuenta.trim() ?? "";

  /** La cuenta que se usa si la fila está vacía, y de quién es. */
  function heredada(uso: UsoContable) {
    const h = heredadas.find((x) => x.uso === uso.valor && !x.tipoTercero);
    // Con una cuenta de existencias propia, la variación de la familia ya no le corresponde.
    if (h && !(uso.valor === "VariacionExistencias" && deExistencias)) return `${conNombre(h.cuenta)}, de ${h.origen}`;
    if (uso.valor === "Existencias") {
      if (clase === "Servicio") return "Un servicio no tiene existencias";
      const suya = clase && existenciasPorClase(clase);
      return suya ? `${conNombre(suya)}, por su clase` : "La de la clase de cada artículo (300 mercaderías, 310 materias primas…)";
    }
    if (uso.valor === "VariacionExistencias") {
      if (clase === "Servicio") return "";
      const de = deExistencias || heredadas.find((x) => x.uso === "Existencias")?.cuenta || (clase && existenciasPorClase(clase));
      return de ? `${conNombre(variacionDe(de))}, por la de existencias` : "La que corresponde a la de existencias (610 para la 300…)";
    }
    return uso.siNo ? `La misma que en ${uso.siNo.toLowerCase()}` : SIN_CUENTA[uso.valor];
  }
  function descripcion(f: FilaCuentaContable, uso: UsoContable) {
    const cuenta = f.cuenta.trim();
    if (!cuenta) return f.excepcion ? "" : heredada(uso);
    const d = describirCuenta(cuenta, plan);
    if (!d) return plan.length > 0 && cuenta.length >= 3 ? "No está en el plan ni cuelga de ninguna de sus cuentas" : "";
    return d.nombre + (d.nueva ? ", se da de alta al contabilizar" : "");
  }

  const guardado = estado.centroGuardado;
  const hayCentros = estado.centros.length > 0 || !!estado.centro || !!estado.centroHeredado;

  if (estado.fallo) return <p className="vacio-ficha">No se han podido leer las cuentas de {empresa}. Cierra la ficha y vuelve a abrirla.</p>;
  if (estado.cargando) return <p className="vacio-ficha">Cargando…</p>;
  return (
    <>
      <h3 className="seccion-ficha">Cuentas en {empresa}</h3>
      {USOS_CUENTA.filter((u) => !u.siNo).map((uso) => (
        <datalist key={uso.valor} id={`${lista}-${uso.valor}`}>
          {elegiblesPara(uso, plan).map((c) => <option key={c.codigo} value={c.codigo}>{c.nombre}</option>)}
        </datalist>
      ))}
      <table className="tabla-ficha tabla-cuentas" aria-label={`Cuentas en ${empresa}`}>
        <thead>
          <tr>
            <th>Operación</th>
            <th>Para</th>
            <th>Cuenta</th>
            <th>Cuenta que se usa</th>
            <th />
          </tr>
        </thead>
        <tbody>
          {USOS_CUENTA.map((uso) => {
            const lado = uso.lado === "cliente" ? "Cliente" : "Proveedor";
            const elegibles = uso.lado === "almacen" ? [] : tipos.filter((t) => (t.ambito === lado || t.ambito === "Ambos") && t.activo !== false);
            return (
              <Fragment key={uso.valor}>
                {filas.filter((f) => f.uso === uso.valor).map((f) => (
                  <tr key={f.clave}>
                    <td>{f.excepcion ? "" : uso.nombre}</td>
                    <td>
                      {f.excepcion ? (
                        <select aria-label={`Tipo de ${uso.lado} de la cuenta de ${uso.nombre.toLowerCase()}`} value={f.tipoTercero} disabled={!puede}
                          onChange={(e) => cambiar(f.clave, { tipoTercero: e.target.value })}>
                          <option value="">Elige un tipo</option>
                          {f.tipoTercero && !elegibles.some((t) => t.nombre === f.tipoTercero) && <option value={f.tipoTercero}>{f.tipoTercero}</option>}
                          {elegibles.map((t) => <option key={t.id} value={t.nombre}>{t.nombre}</option>)}
                        </select>
                      ) : PARA[uso.lado]}
                    </td>
                    <td>
                      <input className="mono" inputMode="numeric" maxLength={12} list={`${lista}-${uso.siNo ?? uso.valor}`} value={f.cuenta} disabled={!puede}
                        aria-label={`Cuenta de ${uso.nombre.toLowerCase()}${f.excepcion ? ` para ${f.tipoTercero || "un tipo"}` : ""}`}
                        onChange={(e) => cambiar(f.clave, { cuenta: e.target.value })} />
                    </td>
                    <td>{descripcion(f, uso)}</td>
                    <td className="acciones-fila">
                      {puede && (f.excepcion ? (
                        <button type="button" className="btn small ghost" aria-label={`Quitar la cuenta de ${uso.nombre.toLowerCase()} para ${f.tipoTercero || "un tipo"}`} onClick={() => quitar(f.clave)}>Quitar</button>
                      ) : elegibles.length > 0 && (
                        <button type="button" className="btn small ghost" aria-label={`Añadir una cuenta de ${uso.nombre.toLowerCase()} para un tipo de ${uso.lado}`} onClick={() => anadir(uso)}>+ Por tipo</button>
                      ))}
                    </td>
                  </tr>
                ))}
                {excepcionesHeredadas(filas, heredadas, uso.valor).map((h) => (
                  <tr key={`${uso.valor}|${h.tipoTercero}`}>
                    <td />
                    <td>{h.tipoTercero}</td>
                    <td />
                    <td>{h.cuenta} {describirCuenta(h.cuenta, plan)?.nombre}, de {h.origen}</td>
                    <td />
                  </tr>
                ))}
              </Fragment>
            );
          })}
        </tbody>
      </table>
      {hayCentros && (
        <>
          <div className="rejilla">
            <h3 className="seccion-ficha">Centro de coste</h3>
            <Campo etiqueta="Centro por defecto" id={`${lista}-centro`} ancho={3}>
              <SelectorCentroCoste id={`${lista}-centro`} centros={estado.centros} valor={estado.centro} disabled={!puede} onCambio={estado.setCentro}
                actual={guardado && `${guardado.texto}${guardado.activo ? "" : " (inactivo)"}`}
                vacio={estado.centroHeredado ? `El de ${estado.centroHeredado.origen} (${estado.centroHeredado.texto})` : "Ninguno"} />
            </Campo>
          </div>
          <p className="nota-campo">Su parte de cada factura o gasto que no indique otro centro va a este, y también su consumo interno.</p>
        </>
      )}
    </>
  );
}
