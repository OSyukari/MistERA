local s,id,T=c59700,59700,Era.Tentacle
function s.initial_effect(c)
	c:EnableReviveLimit()
	T.effect(c,1,EFFECT_TYPE_IGNITION,nil,LOCATION_EXTRA,s.summon,s.ready)
	T.effect(c,2,EFFECT_TYPE_IGNITION,nil,LOCATION_MZONE,s.attach,
		function(e,tp) return Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil) end,nil,s.cost)
	for _,code in ipairs({EFFECT_UPDATE_ATTACK,EFFECT_UPDATE_DEFENSE}) do
		local e=Effect.CreateEffect(c)
		e:SetType(EFFECT_TYPE_SINGLE)
		e:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
		e:SetRange(LOCATION_MZONE)
		e:SetCode(code)
		e:SetValue(function(e) return e:GetHandler():GetOverlayCount()*300 end)
		c:RegisterEffect(e)
	end
end
function s.mat(c,tp,xyz)
	return Era.IsSeedbed(c) and Era.IsFemale(c) and c:GetOriginalType()&TYPE_MONSTER~=0
		and c:IsAbleToRemove() and Duel.GetLocationCountFromEx(tp,tp,c,xyz)>0
end
function s.ready(e,tp)
	local c=e:GetHandler()
	return c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_XYZ,tp,true,false)
		and Duel.IsExistingMatchingCard(s.mat,tp,LOCATION_ONFIELD,0,1,nil,tp,c)
end
function s.summon(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	local g=T.select(tp,HINTMSG_REMOVE,s.mat,LOCATION_ONFIELD,0,1,1,nil,tp,c)
	local tc=g:GetFirst()
	if not tc then return end
	local n=tc:GetOriginalLevel()
	if Duel.Remove(tc,POS_FACEUP,REASON_EFFECT+REASON_MATERIAL+REASON_XYZ)==0 then return end
	c:SetMaterial(g)
	if Duel.SpecialSummonStep(c,SUMMON_TYPE_XYZ,tp,tp,true,false,POS_FACEUP) then
		c:CompleteProcedure()
		Era.AddXyzMaterial(c,tp,n)
		Duel.SpecialSummonComplete()
	end
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:CheckRemoveOverlayCard(tp,1,REASON_COST) end
	c:RemoveOverlayCard(tp,1,1,REASON_COST)
end
function s.filter(c) return T.monster(c) and c:IsAbleToGrave() end
function s.attach(e,tp)
	local c=e:GetHandler()
	local tc=T.select(tp,HINTMSG_TOGRAVE,s.filter,LOCATION_DECK,0,1,1,nil):GetFirst()
	if tc and Duel.SendtoGrave(tc,REASON_EFFECT)>0 and tc:IsLocation(LOCATION_GRAVE) and c:IsRelateToEffect(e) then
		Era.AddXyzMaterial(c,tp,tc:GetLevel())
	end
end
