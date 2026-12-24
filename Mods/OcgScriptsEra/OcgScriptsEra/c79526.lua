-- Slave Prediction Ritual (79526)
-- JP 79526_隷占術の儀式.ERB
local s,id=GetID()
local SET_PP=SET_PREDICTIONPRINCESS or 0xcc
local SET_SPP=SET_SLAVE_PREDICTION_PRINCESS or 0xe76
local TAROTREI=94997874
local TAROTREITH=42932862

function s.initial_effect(c)
	aux.AddCodeList(c,TAROTREI,TAROTREITH)
	-- ① Ritual Summon 1 DARK Ritual Monster or Prediction Princess Tarotrei from hand or GY (can also Tribute S/T Monster Cards if you control a face-up Slave Prediction Princess Pendulum in S/T Zone)
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_RELEASE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	-- ② HOPT GY ignition: if Tarotreith on field or GY, choose 1 flip/recovery effect and lock SS to Prediction Princess
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,0))
	e2:SetCategory(CATEGORY_TODECK+CATEGORY_TOHAND+CATEGORY_POSITION)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id)
	e2:SetCondition(s.gycon)
	e2:SetTarget(s.gytg)
	e2:SetOperation(s.gyop)
	c:RegisterEffect(e2)
end

function s.sppPendST(c)
	return c:IsFaceup() and c:IsSetCard(SET_SPP) and c:IsOriginalType(TYPE_PENDULUM)
end
function s.szMatFilter(c)
	return c:IsFaceup() and c:IsOriginalType(TYPE_MONSTER)
		and not c:IsHasEffect(EFFECT_UNRELEASABLE_EFFECT) and c:GetOriginalLevel()>0
end
function s.ritfilter(c,e,tp)
	return c:IsType(TYPE_RITUAL) and c:IsType(TYPE_MONSTER)
		and (c:IsAttribute(ATTRIBUTE_DARK) or c:IsCode(TAROTREI))
		and c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_RITUAL,tp,false,true)
end
function s.matLevel(mc,rc)
	if mc:IsLocation(LOCATION_SZONE) then
		local lv=mc:GetOriginalLevel()
		if mc:IsSetCard(SET_SPP) and lv==3 and rc:IsAttribute(ATTRIBUTE_DARK) then
			return (lv<<16)+rc:GetLevel()
		end
		return lv
	end
	return mc:GetRitualLevel(rc)
end
function s.getMaterials(tp,rc)
	local mg=Duel.GetRitualMaterial(tp):Filter(function(mc)
		return mc~=rc and mc:IsCanBeRitualMaterial(rc) and mc:IsReleasableByEffect() and mc:GetRitualLevel(rc)>0
	end,nil)
	if Duel.IsExistingMatchingCard(s.sppPendST,tp,LOCATION_SZONE,0,1,nil) then
		local szg=Duel.GetMatchingGroup(s.szMatFilter,tp,LOCATION_SZONE,0,rc)
		mg:Merge(szg)
	end
	return mg
end
function s.canRitual(rc,tp)
	local mg=s.getMaterials(tp,rc)
	local lv=rc:GetLevel()
	if lv<=0 then return false end
	if Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
		return mg:CheckWithSumGreater(s.matLevel,lv,rc)
	end
	return mg:IsExists(function(mc)
		if not mc:IsLocation(LOCATION_MZONE) then return false end
		local mlv=s.matLevel(mc,rc)
		if (mlv&0xffff)>=lv or (mlv>>16)>=lv then return true end
		local rest=mg:Clone()
		rest:RemoveCard(mc)
		return rest:CheckWithSumGreater(s.matLevel,lv-mlv,rc)
	end,1,nil)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		local rg=Duel.GetMatchingGroup(s.ritfilter,tp,LOCATION_HAND+LOCATION_GRAVE,0,nil,e,tp)
		return rg:IsExists(s.canRitual,1,nil,tp)
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_HAND+LOCATION_GRAVE)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local rg=Duel.GetMatchingGroup(aux.NecroValleyFilter(s.ritfilter),tp,LOCATION_HAND+LOCATION_GRAVE,0,nil,e,tp)
	local valid=rg:Filter(s.canRitual,nil,tp)
	if #valid==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local tc=valid:Select(tp,1,1,nil):GetFirst()
	if not tc then return end
	local mg=s.getMaterials(tp,tc)
	local lv=tc:GetLevel()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE)
	local mat
	if Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
		mat=mg:SelectWithSumGreater(tp,s.matLevel,lv,tc)
	else
		mat=mg:FilterSelect(tp,Card.IsLocation,1,1,nil,LOCATION_MZONE)
		local mc=mat:GetFirst()
		local mlv=s.matLevel(mc,tc)
		if (mlv&0xffff)<lv and (mlv>>16)<lv then
			mg:Sub(mat)
			local mat2=mg:SelectWithSumGreater(tp,s.matLevel,lv-mlv,tc)
			mat:Merge(mat2)
		end
	end
	if not mat or #mat==0 then return end
	tc:SetMaterial(mat)
	local szmat=mat:Filter(Card.IsLocation,nil,LOCATION_SZONE)
	local mmat=mat:Clone()
	mmat:Sub(szmat)
	if #mmat>0 then Duel.ReleaseRitualMaterial(mmat) end
	if #szmat>0 then Duel.Release(szmat,REASON_EFFECT+REASON_MATERIAL+REASON_RITUAL) end
	Duel.BreakEffect()
	if Duel.SpecialSummon(tc,SUMMON_TYPE_RITUAL,tp,tp,false,true,POS_FACEUP)>0 then
		tc:CompleteProcedure()
	end
end

function s.reithfilter(c)
	return c:IsCode(TAROTREITH) and (c:IsLocation(LOCATION_GRAVE) or c:IsFaceup())
end
function s.setfilter(c)
	return c:IsFaceup() and c:IsCanTurnSet()
end
function s.gycon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(s.reithfilter,tp,LOCATION_ONFIELD+LOCATION_GRAVE,0,1,nil)
end
function s.gytg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	local b1=c:IsAbleToDeck() and Duel.IsExistingMatchingCard(Card.IsPosition,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil,POS_FACEDOWN_DEFENSE)
	local b2=c:IsAbleToHand() and Duel.IsExistingMatchingCard(s.setfilter,tp,LOCATION_MZONE,0,1,nil)
	if chk==0 then return b1 or b2 end
	local op=0
	if b1 and b2 then
		op=Duel.SelectOption(tp,aux.Stringid(id,1),aux.Stringid(id,2))
	elseif b1 then
		op=0
	else
		op=1
	end
	e:SetLabel(op)
	if op==0 then
		Duel.SetOperationInfo(0,CATEGORY_TODECK,c,1,0,0)
		Duel.SetOperationInfo(0,CATEGORY_POSITION,nil,1,PLAYER_ALL,LOCATION_MZONE)
	else
		Duel.SetOperationInfo(0,CATEGORY_POSITION,nil,1,tp,LOCATION_MZONE)
		Duel.SetOperationInfo(0,CATEGORY_TOHAND,c,1,0,0)
	end
end
function s.gyop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if e:GetLabel()==0 then
		if c:IsRelateToEffect(e) and Duel.SendtoDeck(c,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)>0 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_POSCHANGE)
			local g=Duel.SelectMatchingCard(tp,Card.IsPosition,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil,POS_FACEDOWN_DEFENSE)
			if #g>0 then
				Duel.ChangePosition(g,POS_FACEUP_DEFENSE)
			end
		end
	else
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_POSCHANGE)
		local g=Duel.SelectMatchingCard(tp,s.setfilter,tp,LOCATION_MZONE,0,1,1,nil)
		if #g>0 and Duel.ChangePosition(g,POS_FACEDOWN_DEFENSE)>0 and c:IsRelateToEffect(e) then
			Duel.SendtoHand(c,nil,REASON_EFFECT)
			Duel.ConfirmCards(1-tp,c)
		end
	end
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e1:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	e1:SetTargetRange(1,0)
	e1:SetTarget(function(_,tc) return not tc:IsSetCard(SET_PP) end)
	e1:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(e1,tp)
end
