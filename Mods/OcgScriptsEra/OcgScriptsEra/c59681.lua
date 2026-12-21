-- Sugar Rush Bartender
local s,id=c59681,59681
function s.initial_effect(c)
	aux.AddXyzProcedure(c,nil,4,2)
	Era.Sugar.extra(c,function(e,tp)
		Duel.Recover(tp,500,REASON_EFFECT)
		Duel.Recover(1-tp,500,REASON_EFFECT)
		local c=e:GetHandler()
		if c:IsRelateToEffect(e) and c:IsFaceup() then Era.AddXyzMaterial(c,tp,1) end
	end)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_QUICK_O)
	e:SetCode(EVENT_FREE_CHAIN)
	e:SetRange(LOCATION_MZONE)
	e:SetCategory(CATEGORY_DISABLE+CATEGORY_SPECIAL_SUMMON)
	e:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return e:GetHandler():CheckRemoveOverlayCard(tp,2,REASON_COST) end
		e:GetHandler():RemoveOverlayCard(tp,2,2,REASON_COST)
	end)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(Card.IsFaceup,tp,0,LOCATION_MZONE,1,nil) end
	end)
	e:SetOperation(function(e,tp)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
		local tc=Duel.SelectMatchingCard(tp,Card.IsFaceup,tp,0,LOCATION_MZONE,1,1,nil):GetFirst()
		if not tc or tc:IsImmuneToEffect(e) then return end
		Era.Sugar.disable(e,tc,RESETS_STANDARD+RESET_EVENT)
		Era.Sugar.apply(e,tc,EFFECT_CANNOT_ATTACK,RESETS_STANDARD+RESET_EVENT)
		Era.Sugar.spawn(e,tp,1)
	end)
	c:RegisterEffect(e)
end
