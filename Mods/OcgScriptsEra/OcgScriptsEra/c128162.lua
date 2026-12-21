local s,id=GetID()
function s.initial_effect(c)
	for _,pair in ipairs({{EFFECT_ADD_RACE,RACE_FIEND},{EFFECT_ADD_ATTRIBUTE,ATTRIBUTE_DARK}}) do
		local e=Effect.CreateEffect(c)
		e:SetType(EFFECT_TYPE_SINGLE)
		e:SetCode(pair[1])
		e:SetValue(pair[2])
		c:RegisterEffect(e)
	end
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_SINGLE)
	e:SetCode(EFFECT_CHANGE_LEVEL)
	e:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e:SetRange(LOCATION_MZONE)
	e:SetCondition(function(e) return Duel.IsExistingMatchingCard(s.xyz,e:GetHandlerPlayer(),LOCATION_MZONE,0,1,nil) end)
	e:SetValue(4)
	c:RegisterEffect(e)
end
function s.xyz(tc)
	return tc:IsFaceup() and tc:IsType(TYPE_XYZ) and (tc:IsSetCard(SET_LSWARM) or tc:IsSetCard(SET_CONSTELLAR))
end
