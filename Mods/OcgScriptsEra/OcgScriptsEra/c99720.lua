-- FaⱤꓤ Domination
local s,id=GetID()
local R=Era.Rogue
function s.initial_effect(c)
	R.handTrap(c)
	local e=R.effect(c,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,0,id)
	e:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e:SetCondition(function(e,tp)
		return Duel.GetFlagEffect(tp,id)==0 and Duel.IsExistingMatchingCard(R.master,tp,LOCATION_MZONE,0,1,nil)
	end)
	e:SetCost(R.handCost)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>(c:IsLocation(LOCATION_HAND) and 1 or 0)
			and R.canBind(e,tp,true) end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA+LOCATION_GRAVE)
	end)
	e:SetOperation(function(e,tp)
		Duel.RegisterFlagEffect(tp,id,RESET_PHASE+PHASE_END,0,2)
		R.bind(e,tp,true)
	end)
	c:RegisterEffect(e)
end
