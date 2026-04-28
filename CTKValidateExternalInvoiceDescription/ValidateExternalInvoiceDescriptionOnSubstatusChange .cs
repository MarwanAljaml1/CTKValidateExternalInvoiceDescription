using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;
using System.Linq;


namespace CTKValidateExternalInvoiceDescription
{
    public class CTKValidateExternalInvoiceDescriptionSubstatus : IPlugin
    {
        private const string WorkOrderEntity = "msdyn_workorder";
        private const string WorkOrderSubstatusField = "msdyn_substatus";

        // Work Order Substatus table
        private const string WorkOrderSubstatusEntity = "msdyn_workordersubstatus";

        // Replace with your real logical name from the column you created
        private const string RequireExternalInvoiceDescriptionField = "ctk_externalinvoicedescription";

        // External Invoice table
        private const string ExternalInvoiceEntity = "ctk_externalinvoices";
        private const string ExternalInvoiceWorkOrderField = "ctk_workorder";
        private const string ExternalInvoiceDescriptionField = "ctk_description";

        public void Execute(IServiceProvider serviceProvider)
        {
            ITracingService tracingService =
                (ITracingService)serviceProvider.GetService(typeof(ITracingService));

            IPluginExecutionContext context =
                (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            IOrganizationServiceFactory serviceFactory =
                (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));

            IOrganizationService service =
                serviceFactory.CreateOrganizationService(context.UserId);

            try
            {
                if (context.MessageName != "Update")
                    return;

                if (context.PrimaryEntityName != WorkOrderEntity)
                    return;

                if (!context.InputParameters.Contains("Target") ||
                    !(context.InputParameters["Target"] is Entity target))
                    return;

                // Run only when substatus is being changed
                if (!target.Attributes.Contains(WorkOrderSubstatusField))
                    return;

                EntityReference substatusRef = target.GetAttributeValue<EntityReference>(WorkOrderSubstatusField);
                if (substatusRef == null)
                    return;

                tracingService.Trace("Substatus Id: " + substatusRef.Id);

                // 1) Read selected Work Order Substatus
                Entity substatus = service.Retrieve(
                    WorkOrderSubstatusEntity,
                    substatusRef.Id,
                    new ColumnSet(RequireExternalInvoiceDescriptionField)
                );

                bool requiresDescription =
                    substatus.GetAttributeValue<bool?>(RequireExternalInvoiceDescriptionField) ?? false;

                tracingService.Trace("Requires External Invoice Description: " + requiresDescription);

                if (!requiresDescription)
                    return;

                // 2) Get related External Invoices for this Work Order
                QueryExpression query = new QueryExpression(ExternalInvoiceEntity)
                {
                    ColumnSet = new ColumnSet(ExternalInvoiceDescriptionField),
                    TopCount = 1000
                };

                query.Criteria.AddCondition(
                    ExternalInvoiceWorkOrderField,
                    ConditionOperator.Equal,
                    context.PrimaryEntityId
                );

                EntityCollection externalInvoices = service.RetrieveMultiple(query);

                tracingService.Trace("External invoices count: " + externalInvoices.Entities.Count);

                // Based on your note:
                // only validate when external invoice exists
                if (externalInvoices.Entities.Count == 0)
                    return;

                bool hasEmptyDescription = externalInvoices.Entities.Any(x =>
                    string.IsNullOrWhiteSpace(
                        x.GetAttributeValue<string>(ExternalInvoiceDescriptionField)
                    )
                );

                if (hasEmptyDescription)
                {
                    throw new InvalidPluginExecutionException(
                        "You cannot change the work order status because the related external invoice description is empty. Please fill in the external invoice description and try again."
                    );
                }
            }
            catch (InvalidPluginExecutionException)
            {
                throw;
            }
            catch (Exception ex)
            {
                tracingService.Trace("ValidateExternalInvoiceDescriptionOnSubstatusChange Error: " + ex);
                throw new InvalidPluginExecutionException(
                    "An error occurred in ValidateExternalInvoiceDescriptionOnSubstatusChange plugin: " + ex.Message
                );
            }
        }
    }
}
