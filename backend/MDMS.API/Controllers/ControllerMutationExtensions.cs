using MDMS.Application.DTOs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace MDMS.API.Controllers;

internal static class ControllerMutationExtensions
{
    public static ActionResult ToActionResult<T>(this ControllerBase controller, MutationResult<T> result)
    {
        if (result.Succeeded)
        {
            return controller.Ok(result.Value);
        }

        return controller.ToProblemResult(result.Error!);
    }

    public static ActionResult ToCreatedResult<T>(
        this ControllerBase controller,
        MutationResult<T> result,
        string actionName,
        object? routeValues)
    {
        if (result.Succeeded)
        {
            return controller.CreatedAtAction(actionName, routeValues, result.Value);
        }

        return controller.ToProblemResult(result.Error!);
    }

    public static ObjectResult ToProblemResult(this ControllerBase controller, MutationError error)
    {
        if (error.FieldErrors is { Count: > 0 })
        {
            var modelState = new ModelStateDictionary();
            foreach (var (field, messages) in error.FieldErrors)
            {
                foreach (var message in messages)
                {
                    modelState.AddModelError(field, message);
                }
            }

            var validationDetails = controller.ProblemDetailsFactory.CreateValidationProblemDetails(
                controller.HttpContext,
                modelState,
                statusCode: error.StatusCode,
                title: error.Title,
                detail: error.Detail,
                instance: controller.HttpContext.Request.Path);

            validationDetails.Extensions["errorCode"] = error.ErrorCode;
            return new ObjectResult(validationDetails)
            {
                StatusCode = error.StatusCode
            };
        }

        var problemDetails = controller.ProblemDetailsFactory.CreateProblemDetails(
            controller.HttpContext,
            statusCode: error.StatusCode,
            title: error.Title,
            detail: error.Detail,
            instance: controller.HttpContext.Request.Path);

        problemDetails.Extensions["errorCode"] = error.ErrorCode;
        return new ObjectResult(problemDetails)
        {
            StatusCode = error.StatusCode
        };
    }
}
