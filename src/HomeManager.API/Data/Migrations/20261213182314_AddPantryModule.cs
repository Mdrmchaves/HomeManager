using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HomeManager.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPantryModule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "pantry_items",
                schema: "inventory");

            migrationBuilder.EnsureSchema(
                name: "pantry");

            migrationBuilder.CreateTable(
                name: "api_keys",
                schema: "shared",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    household_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    prefix = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    key_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    scopes = table.Column<string[]>(type: "text[]", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    last_used_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    revoked_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_api_keys", x => x.id);
                    table.ForeignKey(
                        name: "FK_api_keys_households_household_id",
                        column: x => x.household_id,
                        principalSchema: "shared",
                        principalTable: "households",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_api_keys_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "shared",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "idempotency_records",
                schema: "pantry",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    household_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    duplicate_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    status_code = table.Column<int>(type: "integer", nullable: false),
                    response_body = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_idempotency_records", x => x.id);
                    table.ForeignKey(
                        name: "FK_idempotency_records_households_household_id",
                        column: x => x.household_id,
                        principalSchema: "shared",
                        principalTable: "households",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "products",
                schema: "pantry",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    household_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    content_unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    min_quantity = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: true),
                    min_unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    category_id = table.Column<Guid>(type: "uuid", nullable: true),
                    default_location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_products", x => x.id);
                    table.CheckConstraint("ck_products_minimum", "(min_quantity is null) = (min_unit is null) and (min_quantity is null or min_quantity > 0)");
                    table.ForeignKey(
                        name: "FK_products_categories_category_id",
                        column: x => x.category_id,
                        principalSchema: "inventory",
                        principalTable: "categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_products_households_household_id",
                        column: x => x.household_id,
                        principalSchema: "shared",
                        principalTable: "households",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_products_locations_default_location_id",
                        column: x => x.default_location_id,
                        principalSchema: "inventory",
                        principalTable: "locations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "purchases",
                schema: "pantry",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    household_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchased_on = table.Column<DateOnly>(type: "date", nullable: false),
                    store_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    total_amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    currency = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    receipt_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    api_key_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    voided_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    void_operation_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchases", x => x.id);
                    table.ForeignKey(
                        name: "FK_purchases_api_keys_api_key_id",
                        column: x => x.api_key_id,
                        principalSchema: "shared",
                        principalTable: "api_keys",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_purchases_households_household_id",
                        column: x => x.household_id,
                        principalSchema: "shared",
                        principalTable: "households",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_purchases_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "shared",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "shopping_list_items",
                schema: "pantry",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    household_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: true),
                    text = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    requested_quantity = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: true),
                    requested_unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    closed_by_purchase_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_shopping_list_items", x => x.id);
                    table.CheckConstraint("ck_shopping_list_items_requested", "(requested_quantity is null) = (requested_unit is null) and (requested_quantity is null or requested_quantity > 0)");
                    table.CheckConstraint("ck_shopping_list_items_target", "(product_id is null) <> (text is null)");
                    table.ForeignKey(
                        name: "FK_shopping_list_items_households_household_id",
                        column: x => x.household_id,
                        principalSchema: "shared",
                        principalTable: "households",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_shopping_list_items_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "pantry",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_shopping_list_items_purchases_closed_by_purchase_id",
                        column: x => x.closed_by_purchase_id,
                        principalSchema: "pantry",
                        principalTable: "purchases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "stock_lots",
                schema: "pantry",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    household_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(24,12)", precision: 24, scale: 12, nullable: false),
                    package_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    package_content = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: true),
                    brand = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    barcode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    expires_on = table.Column<DateOnly>(type: "date", nullable: true),
                    location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    entered_on = table.Column<DateOnly>(type: "date", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_lots", x => x.id);
                    table.CheckConstraint("ck_stock_lots_package_content", "package_content is null or package_content > 0");
                    table.CheckConstraint("ck_stock_lots_quantity", "quantity >= 0");
                    table.ForeignKey(
                        name: "FK_stock_lots_households_household_id",
                        column: x => x.household_id,
                        principalSchema: "shared",
                        principalTable: "households",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_stock_lots_locations_location_id",
                        column: x => x.location_id,
                        principalSchema: "inventory",
                        principalTable: "locations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_stock_lots_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "pantry",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_stock_lots_purchases_purchase_id",
                        column: x => x.purchase_id,
                        principalSchema: "pantry",
                        principalTable: "purchases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "purchase_lines",
                schema: "pantry",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: true),
                    lot_id = table.Column<Guid>(type: "uuid", nullable: true),
                    description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: false),
                    package_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    package_content = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: true),
                    brand = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    unit_price = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: true),
                    total_price = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_lines", x => x.id);
                    table.CheckConstraint("ck_purchase_lines_quantity", "quantity > 0");
                    table.CheckConstraint("ck_purchase_lines_stock", "(product_id is null) = (lot_id is null) and (product_id is not null or description is not null)");
                    table.ForeignKey(
                        name: "FK_purchase_lines_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "pantry",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_purchase_lines_purchases_purchase_id",
                        column: x => x.purchase_id,
                        principalSchema: "pantry",
                        principalTable: "purchases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_purchase_lines_stock_lots_lot_id",
                        column: x => x.lot_id,
                        principalSchema: "pantry",
                        principalTable: "stock_lots",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "stock_movements",
                schema: "pantry",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    household_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reverts_operation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    lot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    packages_delta = table.Column<decimal>(type: "numeric(24,12)", precision: 24, scale: 12, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    api_key_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_movements", x => x.id);
                    table.CheckConstraint("ck_stock_movements_delta", "packages_delta <> 0");
                    table.CheckConstraint("ck_stock_movements_revert", "(type = 'revert') = (reverts_operation_id is not null)");
                    table.ForeignKey(
                        name: "FK_stock_movements_api_keys_api_key_id",
                        column: x => x.api_key_id,
                        principalSchema: "shared",
                        principalTable: "api_keys",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_stock_movements_households_household_id",
                        column: x => x.household_id,
                        principalSchema: "shared",
                        principalTable: "households",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_stock_movements_stock_lots_lot_id",
                        column: x => x.lot_id,
                        principalSchema: "pantry",
                        principalTable: "stock_lots",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_stock_movements_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "shared",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_api_keys_created_by",
                schema: "shared",
                table: "api_keys",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_api_keys_household_id",
                schema: "shared",
                table: "api_keys",
                column: "household_id");

            migrationBuilder.CreateIndex(
                name: "IX_api_keys_key_hash",
                schema: "shared",
                table: "api_keys",
                column: "key_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_idempotency_records_household_id_duplicate_hash_created_at",
                schema: "pantry",
                table: "idempotency_records",
                columns: new[] { "household_id", "duplicate_hash", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_idempotency_records_household_id_idempotency_key",
                schema: "pantry",
                table: "idempotency_records",
                columns: new[] { "household_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_products_category_id",
                schema: "pantry",
                table: "products",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "IX_products_default_location_id",
                schema: "pantry",
                table: "products",
                column: "default_location_id");

            migrationBuilder.CreateIndex(
                name: "IX_products_household_id_normalized_name",
                schema: "pantry",
                table: "products",
                columns: new[] { "household_id", "normalized_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_lines_lot_id",
                schema: "pantry",
                table: "purchase_lines",
                column: "lot_id");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_lines_product_id",
                schema: "pantry",
                table: "purchase_lines",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_lines_purchase_id",
                schema: "pantry",
                table: "purchase_lines",
                column: "purchase_id");

            migrationBuilder.CreateIndex(
                name: "IX_purchases_api_key_id",
                schema: "pantry",
                table: "purchases",
                column: "api_key_id");

            migrationBuilder.CreateIndex(
                name: "IX_purchases_household_id_purchased_on",
                schema: "pantry",
                table: "purchases",
                columns: new[] { "household_id", "purchased_on" });

            migrationBuilder.CreateIndex(
                name: "IX_purchases_household_id_receipt_key",
                schema: "pantry",
                table: "purchases",
                columns: new[] { "household_id", "receipt_key" },
                unique: true,
                filter: "voided_at is null");

            migrationBuilder.CreateIndex(
                name: "IX_purchases_operation_id",
                schema: "pantry",
                table: "purchases",
                column: "operation_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchases_user_id",
                schema: "pantry",
                table: "purchases",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_shopping_list_items_closed_by_purchase_id",
                schema: "pantry",
                table: "shopping_list_items",
                column: "closed_by_purchase_id");

            migrationBuilder.CreateIndex(
                name: "IX_shopping_list_items_household_id_product_id",
                schema: "pantry",
                table: "shopping_list_items",
                columns: new[] { "household_id", "product_id" },
                unique: true,
                filter: "status = 'open'");

            migrationBuilder.CreateIndex(
                name: "IX_shopping_list_items_product_id",
                schema: "pantry",
                table: "shopping_list_items",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "IX_stock_lots_household_id",
                schema: "pantry",
                table: "stock_lots",
                column: "household_id");

            migrationBuilder.CreateIndex(
                name: "IX_stock_lots_location_id",
                schema: "pantry",
                table: "stock_lots",
                column: "location_id");

            migrationBuilder.CreateIndex(
                name: "IX_stock_lots_product_id",
                schema: "pantry",
                table: "stock_lots",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "IX_stock_lots_purchase_id",
                schema: "pantry",
                table: "stock_lots",
                column: "purchase_id");

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_api_key_id",
                schema: "pantry",
                table: "stock_movements",
                column: "api_key_id");

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_household_id",
                schema: "pantry",
                table: "stock_movements",
                column: "household_id");

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_lot_id",
                schema: "pantry",
                table: "stock_movements",
                column: "lot_id");

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_operation_id",
                schema: "pantry",
                table: "stock_movements",
                column: "operation_id");

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_reverts_operation_id_lot_id",
                schema: "pantry",
                table: "stock_movements",
                columns: new[] { "reverts_operation_id", "lot_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_user_id",
                schema: "pantry",
                table: "stock_movements",
                column: "user_id");

            // Same defence in depth as supabase/sql/2026-11-29_01b: no policies, so only the table owner (the role
            // the API connects with) and roles that bypass RLS can read these tables.
            migrationBuilder.Sql("""
                alter table shared.api_keys             enable row level security;
                alter table pantry.products             enable row level security;
                alter table pantry.stock_lots           enable row level security;
                alter table pantry.stock_movements      enable row level security;
                alter table pantry.purchases            enable row level security;
                alter table pantry.purchase_lines       enable row level security;
                alter table pantry.shopping_list_items  enable row level security;
                alter table pantry.idempotency_records  enable row level security;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "idempotency_records",
                schema: "pantry");

            migrationBuilder.DropTable(
                name: "purchase_lines",
                schema: "pantry");

            migrationBuilder.DropTable(
                name: "shopping_list_items",
                schema: "pantry");

            migrationBuilder.DropTable(
                name: "stock_movements",
                schema: "pantry");

            migrationBuilder.DropTable(
                name: "stock_lots",
                schema: "pantry");

            migrationBuilder.DropTable(
                name: "products",
                schema: "pantry");

            migrationBuilder.DropTable(
                name: "purchases",
                schema: "pantry");

            migrationBuilder.DropTable(
                name: "api_keys",
                schema: "shared");

            migrationBuilder.CreateTable(
                name: "pantry_items",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: true),
                    household_id = table.Column<Guid>(type: "uuid", nullable: false),
                    location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    expiration_date = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    min_quantity = table.Column<decimal>(type: "numeric", nullable: true),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    quantity = table.Column<decimal>(type: "numeric", nullable: false),
                    unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pantry_items", x => x.id);
                    table.ForeignKey(
                        name: "FK_pantry_items_categories_category_id",
                        column: x => x.category_id,
                        principalSchema: "inventory",
                        principalTable: "categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_pantry_items_households_household_id",
                        column: x => x.household_id,
                        principalSchema: "shared",
                        principalTable: "households",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_pantry_items_locations_location_id",
                        column: x => x.location_id,
                        principalSchema: "inventory",
                        principalTable: "locations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_pantry_items_category_id",
                schema: "inventory",
                table: "pantry_items",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "IX_pantry_items_household_id",
                schema: "inventory",
                table: "pantry_items",
                column: "household_id");

            migrationBuilder.CreateIndex(
                name: "IX_pantry_items_location_id",
                schema: "inventory",
                table: "pantry_items",
                column: "location_id");
        }
    }
}
