--ドラグマーラのヴァーハナ・アルバス (Dogmarra Vahana Albaz)
function c39776.initial_effect(c)
	--① While in Monster Zone, name becomes "Fallen of Albaz" (68468459)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e1:SetCode(EFFECT_CHANGE_CODE)
	e1:SetRange(LOCATION_MZONE)
	e1:SetValue(68468459)
	c:RegisterEffect(e1)
	--② Either Main Phase (Quick Effect, HOPT): if you control another "Dogmarra" monster, Fusion Summon using either field including "Fallen of Albaz"
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_FUSION_SUMMON)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,39776)
	e2:SetCondition(c39776.fuscon)
	e2:SetTarget(c39776.fustg)
	e2:SetOperation(c39776.fusop)
	c:RegisterEffect(e2)
	--③ While you control another female monster with ATK > this card's original ATK, this card becomes Female
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_SINGLE)
	e3:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e3:SetCode(EFFECT_ERA_GENDER)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCondition(c39776.femcon)
	e3:SetValue(ERA_GENDER_FEMALE)
	c:RegisterEffect(e3)
end
function c39776.dogfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_DOGMARRA)
end
function c39776.fuscon(e,tp,eg,ep,ev,re,r,rp)
	local ph=Duel.GetCurrentPhase()
	return (ph==PHASE_MAIN1 or ph==PHASE_MAIN2)
		and Duel.IsExistingMatchingCard(c39776.dogfilter,tp,LOCATION_MZONE,0,1,e:GetHandler())
end
function c39776.matfilter(c,e)
	return c:IsFaceup() and c:IsCanBeFusionMaterial() and (not e or not c:IsImmuneToEffect(e))
end
function c39776.albazfilter(c,e,tp,mg,chkf)
	return c:IsCode(68468459) and Duel.IsExistingMatchingCard(c39776.fusfilter,tp,LOCATION_EXTRA,0,1,nil,e,tp,mg,c,chkf)
end
function c39776.fusfilter(c,e,tp,m,gc,chkf)
	return c:IsType(TYPE_FUSION) and c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_FUSION,tp,false,false)
		and c:CheckFusionMaterial(m,gc,chkf)
end
function c39776.fustg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		local chkf=tp
		local mg=Duel.GetMatchingGroup(c39776.matfilter,tp,LOCATION_MZONE,LOCATION_MZONE,nil)
		return mg:IsExists(c39776.albazfilter,1,nil,e,tp,mg,chkf)
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
end
function c39776.fusop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local chkf=tp
	local mg=Duel.GetMatchingGroup(c39776.matfilter,tp,LOCATION_MZONE,LOCATION_MZONE,nil,e)
	local albazg=mg:Filter(c39776.albazfilter,nil,e,tp,mg,chkf)
	if #albazg==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FMATERIAL)
	local gc=albazg:Select(tp,1,1,nil):GetFirst()
	local sg=Duel.GetMatchingGroup(c39776.fusfilter,tp,LOCATION_EXTRA,0,nil,e,tp,mg,gc,chkf)
	if #sg==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local tc=sg:Select(tp,1,1,nil):GetFirst()
	local mat=Duel.SelectFusionMaterial(tp,tc,mg,gc,chkf)
	tc:SetMaterial(mat)
	Duel.SendtoGrave(mat,REASON_EFFECT+REASON_MATERIAL+REASON_FUSION)
	Duel.BreakEffect()
	if Duel.SpecialSummon(tc,SUMMON_TYPE_FUSION,tp,tp,false,false,POS_FACEUP)>0 then
		tc:CompleteProcedure()
		if not tc:IsAttribute(ATTRIBUTE_LIGHT) then
			Era.GrantTouch(tc)
			Era.SetGender(tc,c,ERA_GENDER_FEMALE)
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_DISABLE)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e1)
			local e2=Effect.CreateEffect(c)
			e2:SetType(EFFECT_TYPE_SINGLE)
			e2:SetCode(EFFECT_DISABLE_EFFECT)
			e2:SetValue(RESET_TURN_SET)
			e2:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e2)
		end
		-- JP 39776 L197-212: fires whenever Fusion Summon succeeds, even for LIGHT Fusion Monsters
		Era.Trigger(c,"convert",c,0,c)
	end
end
function c39776.femcon(e)
	local c=e:GetHandler()
	local atk=c:GetBaseAttack()
	return Duel.IsExistingMatchingCard(function(tc)
		return Era.FemaleFilter(tc) and tc:GetAttack()>atk
	end,e:GetHandlerPlayer(),LOCATION_MZONE,0,1,c)
end
