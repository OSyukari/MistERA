--RUM－望まぬ戴冠式 (Rank-Up-Magic Unwanted Coronation)
function c79652.initial_effect(c)
	--① Target 1 face-up female on either field (other than Princess Goblin): banish it, Xyz Summon Princess Goblin & copy name
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_REMOVE+CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetTarget(c79652.target)
	e1:SetOperation(c79652.activate)
	c:RegisterEffect(e1)
end
function c79652.tgfilter(c,e,tp)
	return Era.FemaleFilter(c) and not c:IsOriginalCodeRule(59652) and c:IsAbleToRemove()
		and Duel.IsExistingMatchingCard(c79652.spfilter,tp,LOCATION_EXTRA,0,1,nil,e,tp,c)
end
function c79652.spfilter(c,e,tp,mc)
	return c:IsOriginalCodeRule(59652) and c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_XYZ,tp,true,false)
		and Duel.GetLocationCountFromEx(tp,tp,mc,c)>0
end
function c79652.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and c79652.tgfilter(chkc,e,tp) end
	if chk==0 then return Duel.IsExistingTarget(c79652.tgfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil,e,tp) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g=Duel.SelectTarget(tp,c79652.tgfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil,e,tp)
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,g,1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
end
function c79652.activate(e,tp,eg,ep,ev,re,r,rp)
	local tc=Duel.GetFirstTarget()
	if not tc or not tc:IsRelateToEffect(e) then return end
	local fcode,fowner=Era.OriginCode(tc),Era.OriginOwner(tc)
	if Duel.Remove(tc,POS_FACEUP,REASON_EFFECT)>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local g=Duel.SelectMatchingCard(tp,c79652.spfilter,tp,LOCATION_EXTRA,0,1,1,nil,e,tp,nil)
		local sc=g:GetFirst()
		if sc and Duel.SpecialSummon(sc,SUMMON_TYPE_XYZ,tp,tp,true,false,POS_FACEUP)>0 then
			sc:CompleteProcedure()
			Era.AddXyzMaterial(sc,tp,1)
			Era.SetStoredCharacter(sc,e:GetHandler(),fcode,fowner)
			local doer=Era.GoblinDoer(tp,e:GetHandler())
			if doer and Era.HasPenis(doer) then
				Era.Trigger(e:GetHandler(),"crown",tc,0,doer)
			end
		end
	end
end
