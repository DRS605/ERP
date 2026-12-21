import { Fragment, useId } from "react";
import { sesion } from "../lib/sesion";
import {
  describirCuenta, excepcionesHeredadas, filaExcepcion, USOS_CUENTA, type EstadoCuentasContables, type FilaCuentaContable, type UsoContable,
} from "../lib/cuentasContables";

const SIN_CUENTA: Record<string, string> = {
  Ventas: "La de las reglas de contabilización o la general (705)",
  Compras: "La del proveedor, la de las reglas o la general (629)",
};

/** Cuentas contables de un artículo o familia: una por operación, sus excepciones por tipo de tercero y las que hereda. */
export function CuentasContables({ estado }: { estado: EstadoCuentasContables }) {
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

  /** La cuenta que se usa si la fila está vacía, y de quién es. */
  function heredada(uso: UsoContable) {
    const h = heredadas.find((x) => x.uso === uso.valor && !x.tipoTercero);
    if (h) return `${h.cuenta} ${describirCuenta(h.cuenta, plan)?.nombre ?? ""}`.trim() + `, de ${h.origen}`;
    return uso.siNo ? `La misma que en ${uso.siNo.toLowerCase()}` : SIN_CUENTA[uso.valor];
  }
  function descripcion(f: FilaCuentaContable, uso: UsoContable) {
    const cuenta = f.cuenta.trim();
    if (!cuenta) return f.excepcion ? "" : heredada(uso);
    const d = describirCuenta(cuenta, plan);
    if (!d) return plan.length > 0 && cuenta.length >= 3 ? "No está en el plan ni cuelga de ninguna de sus cuentas" : "";
    return d.nombre + (d.nueva ? ", se da de alta al contabilizar" : "");
  }

  if (estado.fallo) return <p className="vacio-ficha">No se han podido leer las cuentas de {empresa}. Cierra la ficha y vuelve a abrirla.</p>;
  if (estado.cargando) return <p className="vacio-ficha">Cargando…</p>;
  return (
    <>
      <h3 className="seccion-ficha">Cuentas en {empresa}</h3>
      {["7", "632"].map((grupos) => (
        <datalist key={grupos} id={`${lista}-${grupos}`}>
          {[...grupos].flatMap((g) => plan.filter((c) => c.codigo[0] === g)).map((c) => (
            <option key={c.codigo} value={c.codigo}>{c.nombre}</option>
          ))}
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
            const elegibles = tipos.filter((t) => (t.ambito === lado || t.ambito === "Ambos") && t.activo !== false);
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
                      ) : uso.lado === "cliente" ? "Todos los clientes" : "Todos los proveedores"}
                    </td>
                    <td>
                      <input className="mono" inputMode="numeric" maxLength={12} list={`${lista}-${uso.grupos}`} value={f.cuenta} disabled={!puede}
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
    </>
  );
}
