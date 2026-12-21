-- Sealed Toy - Milker
function c79641.initial_effect(c)
	Era.Toys.init(c)
	for _,code in ipairs({EFFECT_UPDATE_ATTACK,EFFECT_UPDATE_DEFENSE}) do
		local e=Effect.CreateEffect(c)
		e:SetType(EFFECT_TYPE_FIELD)
		e:SetCode(code)
		e:SetRange(LOCATION_ONFIELD)
		e:SetTargetRange(0,LOCATION_MZONE)
		e:SetCondition(Era.Toys.active)
		e:SetValue(function(e) return -300*Era.Toys.count(e:GetHandlerPlayer(),true) end)
		c:RegisterEffect(e)
	end
end
