import oracledb from "oracledb";

oracledb.fetchAsString = [oracledb.CLOB];

export function resolveOracleConnectString({ connectString, host, port, serviceName }) {
  const explicitConnectString = String(connectString || "").trim();
  if (explicitConnectString) return explicitConnectString;

  const hostname = String(host || "").trim();
  const service = String(serviceName || "").trim();
  const numericPort = Number(port || 1521);
  if (!hostname || !service) {
    throw new Error("Set ORACLE_CONNECT_STRING or both ORACLE_HOST and ORACLE_SERVICE_NAME.");
  }
  if (!Number.isInteger(numericPort) || numericPort < 1 || numericPort > 65535) {
    throw new Error("ORACLE_PORT must be a valid TCP port.");
  }
  return `${hostname}:${numericPort}/${service}`;
}

export function resolveOraclePrivilege(value) {
  const privilege = String(value || "").trim().toUpperCase();
  if (!privilege || privilege === "NORMAL") return undefined;
  if (privilege !== "SYSDBA") {
    throw new Error("ORACLE_PRIVILEGE must be empty or 'SYSDBA'.");
  }
  return oracledb.SYSDBA;
}

function mapProduct(row) {
  return {
    id: row.id,
    name: row.name,
    category: row.category,
    price: Number(row.price),
    price500: Number(row.price500),
    compareAt: row.compare_at === null ? null : Number(row.compare_at),
    image: row.image,
    description: row.description || "",
    stock: Number(row.stock),
    rating: Number(row.rating),
    badge: row.badge || "",
  };
}

function mapCustomer(row) {
  return {
    id: row.id,
    name: row.name,
    email: row.email,
    ...(row.username ? { username: row.username } : {}),
    phone: row.phone || "",
    address: row.address || "",
    passwordHash: row.password_hash || "",
    role: row.role,
    createdAt: row.created_at || "",
  };
}

const createStatements = [
  `CREATE TABLE siri_products (
    id VARCHAR2(100 CHAR) PRIMARY KEY,
    sort_order NUMBER(10) NOT NULL,
    name VARCHAR2(255 CHAR) NOT NULL,
    category VARCHAR2(100 CHAR) NOT NULL,
    price NUMBER(12,2) NOT NULL,
    price500 NUMBER(12,2) NOT NULL,
    compare_at NUMBER(12,2),
    image CLOB NOT NULL,
    description CLOB,
    stock NUMBER(10) NOT NULL,
    rating NUMBER(4,2) NOT NULL,
    badge VARCHAR2(255 CHAR)
  )`,
  `CREATE TABLE siri_customers (
    id VARCHAR2(100 CHAR) PRIMARY KEY,
    sort_order NUMBER(10) NOT NULL,
    name VARCHAR2(255 CHAR) NOT NULL,
    email VARCHAR2(320 CHAR) NOT NULL,
    username VARCHAR2(191 CHAR),
    phone VARCHAR2(64 CHAR),
    address CLOB,
    password_hash VARCHAR2(255 CHAR),
    role VARCHAR2(32 CHAR) NOT NULL,
    created_at VARCHAR2(40 CHAR),
    CONSTRAINT uq_siri_customers_email UNIQUE (email),
    CONSTRAINT uq_siri_customers_username UNIQUE (username)
  )`,
  `CREATE TABLE siri_admin_users (
    id VARCHAR2(100 CHAR) PRIMARY KEY,
    username VARCHAR2(64 CHAR) NOT NULL,
    password_hash VARCHAR2(255 CHAR) NOT NULL,
    created_at VARCHAR2(40 CHAR) NOT NULL,
    CONSTRAINT uq_siri_admin_users_username UNIQUE (username)
  )`,
  `CREATE TABLE siri_orders (
    id VARCHAR2(100 CHAR) PRIMARY KEY,
    sort_order NUMBER(10) NOT NULL,
    customer VARCHAR2(255 CHAR) NOT NULL,
    email VARCHAR2(320 CHAR) NOT NULL,
    address CLOB,
    total NUMBER(12,2) NOT NULL,
    status VARCHAR2(32 CHAR) NOT NULL,
    created_at VARCHAR2(40 CHAR)
  )`,
  `CREATE TABLE siri_order_items (
    order_id VARCHAR2(100 CHAR) NOT NULL,
    sort_order NUMBER(10) NOT NULL,
    product_id VARCHAR2(100 CHAR) NOT NULL,
    name VARCHAR2(255 CHAR) NOT NULL,
    item_size VARCHAR2(10 CHAR) NOT NULL,
    price NUMBER(12,2) NOT NULL,
    image CLOB,
    quantity NUMBER(10) NOT NULL,
    CONSTRAINT pk_siri_order_items PRIMARY KEY (order_id, sort_order),
    CONSTRAINT fk_siri_order_items_order FOREIGN KEY (order_id)
      REFERENCES siri_orders (id) ON DELETE CASCADE
  )`,
  `CREATE TABLE siri_order_metadata (
    order_id VARCHAR2(100 CHAR) PRIMARY KEY,
    metadata_json CLOB NOT NULL,
    CONSTRAINT fk_siri_order_metadata_order FOREIGN KEY (order_id)
      REFERENCES siri_orders (id) ON DELETE CASCADE
  )`,
  `CREATE TABLE siri_payment_sessions (
    gateway_order_id VARCHAR2(100 CHAR) PRIMARY KEY,
    payment_json CLOB NOT NULL
  )`,
  `CREATE TABLE siri_support_tickets (
    id VARCHAR2(100 CHAR) PRIMARY KEY,
    ticket_json CLOB NOT NULL
  )`,
  `CREATE TABLE siri_product_searches (
    product_id VARCHAR2(100 CHAR) NOT NULL,
    product_name VARCHAR2(255 CHAR) NOT NULL,
    search_date VARCHAR2(10 CHAR) NOT NULL,
    visitor_hash VARCHAR2(64 CHAR) NOT NULL,
    search_term VARCHAR2(100 CHAR) NOT NULL,
    search_count NUMBER(10) NOT NULL,
    last_searched_at VARCHAR2(40 CHAR) NOT NULL,
    CONSTRAINT pk_siri_product_searches PRIMARY KEY (product_id, search_date, visitor_hash)
  )`,
  `CREATE TABLE siri_settings (
    setting_key VARCHAR2(64 CHAR) PRIMARY KEY,
    setting_value VARCHAR2(4000 CHAR)
  )`,
  "CREATE INDEX idx_siri_products_category ON siri_products (category)",
  "CREATE INDEX idx_siri_orders_email ON siri_orders (email)",
  "CREATE INDEX idx_siri_orders_status ON siri_orders (status)",
  "CREATE INDEX idx_siri_search_date ON siri_product_searches (search_date)",
];

function clob(value) {
  return { val: String(value), type: oracledb.CLOB };
}

function jsonString(value) {
  return clob(JSON.stringify(value));
}

async function createIfMissing(connection, statement) {
  try {
    await connection.execute(statement);
  } catch (error) {
    if (error.errorNum !== 955) throw error;
  }
}

export function createOracleStorage(config) {
  const connectString = resolveOracleConnectString(config);
  const privilege = resolveOraclePrivilege(config.privilege);
  if (privilege === oracledb.SYSDBA) {
    if (config.clientLibDir) oracledb.initOracleClient({ libDir: config.clientLibDir });
    else oracledb.initOracleClient();
  }

  const poolPromise = oracledb.createPool({
    user: config.user,
    password: config.password,
    connectString,
    ...(privilege ? { privilege } : {}),
    poolMin: 1,
    poolMax: 10,
    poolIncrement: 1,
    queueTimeout: 10000,
  });

  async function withConnection(callback) {
    const pool = await poolPromise;
    const connection = await pool.getConnection();
    try {
      return await callback(connection);
    } finally {
      await connection.close();
    }
  }

  async function initialize() {
    await withConnection(async (connection) => {
      for (const statement of createStatements) {
        await createIfMissing(connection, statement);
      }
    });
  }

  async function load() {
    return withConnection(async (connection) => {
      const countsResult = await connection.execute(`SELECT
        (SELECT COUNT(*) FROM siri_products) AS "products_count",
        (SELECT COUNT(*) FROM siri_customers) AS "customers_count",
        (SELECT COUNT(*) FROM siri_admin_users) AS "admin_users_count",
        (SELECT COUNT(*) FROM siri_orders) AS "orders_count",
        (SELECT COUNT(*) FROM siri_payment_sessions) AS "payments_count",
        (SELECT COUNT(*) FROM siri_order_items) AS "items_count",
        (SELECT COUNT(*) FROM siri_order_metadata) AS "metadata_count",
        (SELECT COUNT(*) FROM siri_support_tickets) AS "tickets_count",
        (SELECT COUNT(*) FROM siri_product_searches) AS "product_searches_count",
        (SELECT COUNT(*) FROM siri_settings) AS "settings_count"
        FROM dual`, {}, { outFormat: oracledb.OUT_FORMAT_OBJECT });
      const counts = countsResult.rows[0];
      if (Number(counts.products_count) + Number(counts.customers_count)
        + Number(counts.admin_users_count) + Number(counts.orders_count) + Number(counts.payments_count)
        + Number(counts.items_count) + Number(counts.metadata_count)
        + Number(counts.tickets_count) + Number(counts.product_searches_count)
        + Number(counts.settings_count) === 0) return null;

      const productResult = await connection.execute(`SELECT
        id AS "id", name AS "name", category AS "category", price AS "price",
        price500 AS "price500", compare_at AS "compare_at", image AS "image",
        description AS "description", stock AS "stock", rating AS "rating",
        badge AS "badge"
        FROM siri_products ORDER BY sort_order`, {}, { outFormat: oracledb.OUT_FORMAT_OBJECT });
      const customerResult = await connection.execute(`SELECT
        id AS "id", name AS "name", email AS "email", username AS "username",
        phone AS "phone", address AS "address", password_hash AS "password_hash",
        role AS "role", created_at AS "created_at"
        FROM siri_customers ORDER BY sort_order`, {}, { outFormat: oracledb.OUT_FORMAT_OBJECT });
      const adminUserResult = await connection.execute(`SELECT
        id AS "id", username AS "username", password_hash AS "password_hash",
        created_at AS "created_at"
        FROM siri_admin_users ORDER BY created_at, username`, {}, { outFormat: oracledb.OUT_FORMAT_OBJECT });
      const orderResult = await connection.execute(`SELECT
        id AS "id", customer AS "customer", email AS "email", address AS "address",
        total AS "total", status AS "status", created_at AS "created_at"
        FROM siri_orders ORDER BY sort_order`, {}, { outFormat: oracledb.OUT_FORMAT_OBJECT });
      const itemResult = await connection.execute(`SELECT
        order_id AS "order_id", sort_order AS "sort_order",
        product_id AS "product_id", name AS "name", item_size AS "size",
        price AS "price", image AS "image", quantity AS "quantity"
        FROM siri_order_items ORDER BY order_id, sort_order`, {}, { outFormat: oracledb.OUT_FORMAT_OBJECT });
      const metadataResult = await connection.execute(`SELECT
        order_id AS "order_id", metadata_json AS "metadata_json"
        FROM siri_order_metadata`, {}, { outFormat: oracledb.OUT_FORMAT_OBJECT });
      const paymentResult = await connection.execute(`SELECT
        payment_json AS "payment_json"
        FROM siri_payment_sessions`, {}, { outFormat: oracledb.OUT_FORMAT_OBJECT });
      const ticketResult = await connection.execute(`SELECT
        ticket_json AS "ticket_json"
        FROM siri_support_tickets ORDER BY id`, {}, { outFormat: oracledb.OUT_FORMAT_OBJECT });
      const searchResult = await connection.execute(`SELECT
        product_id AS "product_id", product_name AS "product_name",
        search_date AS "search_date", visitor_hash AS "visitor_hash",
        search_term AS "search_term", search_count AS "search_count",
        last_searched_at AS "last_searched_at"
        FROM siri_product_searches ORDER BY search_date, product_id`, {}, { outFormat: oracledb.OUT_FORMAT_OBJECT });
      const settingsResult = await connection.execute(`SELECT
        setting_value AS "setting_value"
        FROM siri_settings WHERE setting_key = :settingKey`, { settingKey: "catalogVersion" }, { outFormat: oracledb.OUT_FORMAT_OBJECT });

      const itemsByOrder = new Map();
      for (const row of itemResult.rows) {
        const items = itemsByOrder.get(row.order_id) || [];
        items.push({
          productId: row.product_id,
          name: row.name,
          size: row.size,
          price: Number(row.price),
          image: row.image || "",
          quantity: Number(row.quantity),
        });
        itemsByOrder.set(row.order_id, items);
      }

      const orders = orderResult.rows.map((row) => ({
        id: row.id,
        customer: row.customer,
        email: row.email,
        address: row.address || "",
        items: itemsByOrder.get(row.id) || [],
        total: Number(row.total),
        status: row.status,
        createdAt: row.created_at || "",
      }));
      const metadataByOrder = new Map(metadataResult.rows.map((row) => [row.order_id, JSON.parse(row.metadata_json)]));
      for (const order of orders) Object.assign(order, metadataByOrder.get(order.id) || {});

      return {
        products: productResult.rows.map(mapProduct),
        customers: customerResult.rows.map(mapCustomer),
        adminUsers: adminUserResult.rows.map((row) => ({
          id: row.id,
          name: row.username,
          email: "",
          username: row.username,
          passwordHash: row.password_hash,
          role: "admin",
          createdAt: row.created_at,
        })),
        orders,
        payments: paymentResult.rows.map((row) => JSON.parse(row.payment_json)),
        supportTickets: ticketResult.rows.map((row) => JSON.parse(row.ticket_json)),
        productSearches: searchResult.rows.map((row) => ({
          productId: row.product_id,
          productName: row.product_name,
          searchDate: row.search_date,
          visitorHash: row.visitor_hash,
          searchTerm: row.search_term,
          searchCount: Number(row.search_count),
          lastSearchedAt: row.last_searched_at,
        })),
        catalogVersion: settingsResult.rows[0]?.setting_value || "",
      };
    });
  }

  async function isEmpty() {
    return withConnection(async (connection) => {
      const result = await connection.execute(`SELECT
        (SELECT COUNT(*) FROM siri_products)
        + (SELECT COUNT(*) FROM siri_customers)
        + (SELECT COUNT(*) FROM siri_admin_users)
        + (SELECT COUNT(*) FROM siri_orders)
        + (SELECT COUNT(*) FROM siri_order_items)
        + (SELECT COUNT(*) FROM siri_order_metadata)
        + (SELECT COUNT(*) FROM siri_payment_sessions)
        + (SELECT COUNT(*) FROM siri_support_tickets)
        + (SELECT COUNT(*) FROM siri_product_searches)
        + (SELECT COUNT(*) FROM siri_settings) AS "row_count"
        FROM dual`, {}, { outFormat: oracledb.OUT_FORMAT_OBJECT });
      return Number(result.rows[0].row_count) === 0;
    });
  }

  async function save(data) {
    return withConnection(async (connection) => {
      try {
        await connection.execute("DELETE FROM siri_order_items");
        await connection.execute("DELETE FROM siri_order_metadata");
        await connection.execute("DELETE FROM siri_orders");
        await connection.execute("DELETE FROM siri_payment_sessions");
        await connection.execute("DELETE FROM siri_support_tickets");
        await connection.execute("DELETE FROM siri_admin_users");
        await connection.execute("DELETE FROM siri_customers");
        await connection.execute("DELETE FROM siri_products");

        for (const [index, product] of data.products.entries()) {
          await connection.execute(`INSERT INTO siri_products
            (id, sort_order, name, category, price, price500, compare_at, image,
             description, stock, rating, badge)
            VALUES (:id, :sortOrder, :name, :category, :price, :price500,
                    :compareAt, :image, :description, :stock, :rating, :badge)`, {
            id: product.id,
            sortOrder: index,
            name: product.name,
            category: product.category,
            price: Number(product.price),
            price500: Number(product.price500 ?? product.price * 2),
            compareAt: product.compareAt ?? null,
            image: clob(product.image),
            description: product.description || null,
            stock: Number(product.stock || 0),
            rating: Number(product.rating || 0),
            badge: product.badge || null,
          });
        }

        for (const [index, customer] of data.customers.entries()) {
          await connection.execute(`INSERT INTO siri_customers
            (id, sort_order, name, email, username, phone, address,
             password_hash, role, created_at)
            VALUES (:id, :sortOrder, :name, :email, :username, :phone, :address,
                    :passwordHash, :role, :createdAt)`, {
            id: customer.id,
            sortOrder: index,
            name: customer.name,
            email: customer.email,
            username: customer.username || null,
            phone: customer.phone || null,
            address: customer.address ? clob(customer.address) : null,
            passwordHash: customer.passwordHash || null,
            role: customer.role || "customer",
            createdAt: customer.createdAt || null,
          });
        }

        for (const admin of data.adminUsers || []) {
          await connection.execute(`INSERT INTO siri_admin_users
            (id, username, password_hash, created_at)
            VALUES (:id, :username, :passwordHash, :createdAt)`, {
            id: admin.id,
            username: admin.username,
            passwordHash: admin.passwordHash,
            createdAt: admin.createdAt,
          });
        }

        for (const [index, order] of data.orders.entries()) {
          await connection.execute(`INSERT INTO siri_orders
            (id, sort_order, customer, email, address, total, status, created_at)
            VALUES (:id, :sortOrder, :customer, :email, :address, :total, :status, :createdAt)`, {
            id: order.id,
            sortOrder: index,
            customer: order.customer,
            email: order.email,
            address: order.address ? clob(order.address) : null,
            total: Number(order.total),
            status: order.status,
            createdAt: order.createdAt || null,
          });
        }

        for (const order of data.orders) {
          const metadata = {
            ...(order.shipping ? { shipping: order.shipping } : {}),
            ...(order.paymentId ? { paymentId: order.paymentId } : {}),
            ...(order.shiprocketOrderId ? { shiprocketOrderId: order.shiprocketOrderId } : {}),
            ...(order.shiprocketShipmentId ? { shiprocketShipmentId: order.shiprocketShipmentId } : {}),
            ...(order.awbCode ? { awbCode: order.awbCode } : {}),
            ...(order.trackingUrl ? { trackingUrl: order.trackingUrl } : {}),
            ...(order.courierName ? { courierName: order.courierName } : {}),
            ...(order.shiprocketChannelOrderId ? { shiprocketChannelOrderId: order.shiprocketChannelOrderId } : {}),
            ...(order.shiprocketStatus ? { shiprocketStatus: order.shiprocketStatus } : {}),
            ...(order.pickupRequested ? { pickupRequested: true } : {}),
            ...(order.pickupRequestedAt ? { pickupRequestedAt: order.pickupRequestedAt } : {}),
            ...(order.trackingHistory ? { trackingHistory: order.trackingHistory } : {}),
            ...(order.notificationStatus ? { notificationStatus: order.notificationStatus } : {}),
          };
          if (Object.keys(metadata).length) {
            await connection.execute(`INSERT INTO siri_order_metadata
              (order_id, metadata_json) VALUES (:orderId, :metadata)`, {
              orderId: order.id,
              metadata: jsonString(metadata),
            });
          }

          for (const [index, item] of (order.items || []).entries()) {
            await connection.execute(`INSERT INTO siri_order_items
              (order_id, sort_order, product_id, name, item_size, price, image, quantity)
              VALUES (:orderId, :sortOrder, :productId, :name, :itemSize, :price, :image, :quantity)`, {
              orderId: order.id,
              sortOrder: index,
              productId: item.productId,
              name: item.name,
              itemSize: item.size || "250g",
              price: Number(item.price),
              image: item.image ? clob(item.image) : null,
              quantity: Number(item.quantity),
            });
          }
        }

        for (const payment of data.payments || []) {
          await connection.execute(`INSERT INTO siri_payment_sessions
            (gateway_order_id, payment_json) VALUES (:gatewayOrderId, :payment)`, {
            gatewayOrderId: payment.gatewayOrderId,
            payment: jsonString(payment),
          });
        }

        for (const ticket of data.supportTickets || []) {
          await connection.execute(`INSERT INTO siri_support_tickets
            (id, ticket_json) VALUES (:id, :ticket)`, {
            id: ticket.id,
            ticket: jsonString(ticket),
          });
        }

        await connection.execute(`MERGE INTO siri_settings target
          USING (SELECT :settingKey AS setting_key, :settingValue AS setting_value FROM dual) source
          ON (target.setting_key = source.setting_key)
          WHEN MATCHED THEN UPDATE SET target.setting_value = source.setting_value
          WHEN NOT MATCHED THEN INSERT (setting_key, setting_value)
            VALUES (source.setting_key, source.setting_value)`, {
          settingKey: "catalogVersion",
          settingValue: data.catalogVersion || null,
        });
        await connection.commit();
      } catch (error) {
        await connection.rollback();
        throw error;
      }
    });
  }

  async function recordProductSearches(products, searchDate, visitorHash, searchTerm, searchedAt) {
    return withConnection(async (connection) => {
      try {
        for (const product of products) {
          await connection.execute(`MERGE INTO siri_product_searches target
            USING (SELECT :productId AS product_id, :searchDate AS search_date,
                          :visitorHash AS visitor_hash FROM dual) source
            ON (target.product_id = source.product_id
                AND target.search_date = source.search_date
                AND target.visitor_hash = source.visitor_hash)
            WHEN MATCHED THEN UPDATE SET
              target.product_name = :productName,
              target.search_term = :searchTerm,
              target.search_count = target.search_count + 1,
              target.last_searched_at = :searchedAt
            WHEN NOT MATCHED THEN INSERT
              (product_id, product_name, search_date, visitor_hash,
               search_term, search_count, last_searched_at)
              VALUES (:productId, :productName, :searchDate, :visitorHash,
                      :searchTerm, 1, :searchedAt)`, {
            productId: product.id,
            productName: product.name,
            searchDate,
            visitorHash,
            searchTerm,
            searchedAt,
          });
        }
        await connection.commit();
      } catch (error) {
        await connection.rollback();
        throw error;
      }
    });
  }

  async function getProductSearchAnalytics(periodDays = 30) {
    const firstDay = new Date(Date.now() - (Math.max(1, periodDays) - 1) * 24 * 60 * 60 * 1000)
      .toISOString().slice(0, 10);
    return withConnection(async (connection) => {
      const summaryResult = await connection.execute(`SELECT
        NVL(SUM(search_count), 0) AS "total_searches",
        COUNT(DISTINCT visitor_hash) AS "unique_browsers"
        FROM siri_product_searches WHERE search_date >= :firstDay`, { firstDay }, {
        outFormat: oracledb.OUT_FORMAT_OBJECT,
      });
      const productResult = await connection.execute(`SELECT
        product_id AS "product_id", product_name AS "product_name",
        SUM(search_count) AS "searches", COUNT(DISTINCT visitor_hash) AS "unique_browsers"
        FROM siri_product_searches
        WHERE search_date >= :firstDay
        GROUP BY product_id, product_name
        ORDER BY SUM(search_count) DESC, COUNT(DISTINCT visitor_hash) DESC`,
      { firstDay }, { outFormat: oracledb.OUT_FORMAT_OBJECT });
      const summary = summaryResult.rows[0];
      return {
        periodDays,
        totalSearches: Number(summary.total_searches),
        uniqueBrowsers: Number(summary.unique_browsers),
        products: productResult.rows.map((row) => ({
          productId: row.product_id,
          productName: row.product_name,
          searches: Number(row.searches),
          uniqueBrowsers: Number(row.unique_browsers),
        })),
      };
    });
  }

  async function pruneProductSearchAnalytics(retentionDate) {
    return withConnection(async (connection) => {
      await connection.execute("DELETE FROM siri_product_searches WHERE search_date < :retentionDate", { retentionDate });
      await connection.commit();
    });
  }

  return {
    initialize,
    load,
    isEmpty,
    save,
    recordProductSearches,
    getProductSearchAnalytics,
    pruneProductSearchAnalytics,
    close: async () => {
      const pool = await poolPromise;
      await pool.close(10);
    },
  };
}
