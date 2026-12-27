--39222 双成神 An=gy (Hermaphrodite God An=gy)
local s,id=GetID()
function s.initial_effect(c)
	c:EnableReviveLimit()
	--Cannot be Normal Summoned/Set; Special Summon from hand by Tributing 1 genderless + 1 female + 1 male from either field during a turn you have not Special Summoned
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e0:SetCode(EFFECT_SPSUMMON_CONDITION)
	c:RegisterEffect(e0)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_SPSUMMON_PROC)
	e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e1:SetRange(LOCATION_HAND)
	e1:SetCondition(s.spcon)
	e1:SetTarget(s.sptg)
	e1:SetOperation(s.spop)
	c:RegisterEffect(e1)
	--Opponent cannot activate cards/effects in response to its Special Summon
	local e1b=Effect.CreateEffect(c)
	e1b:SetType(EFFECT_TYPE_SINGLE)
	e1b:SetCode(EFFECT_CANNOT_DISABLE_SPSUMMON)
	e1b:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	c:RegisterEffect(e1b)
	--① Mandatory on Special Summon: rest-of-duel Futanari + Aroused + 50% negate opp aroused monsters; then both players SS as many ERA/gendered monsters as possible (effects negated); cannot SS rest of turn
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,0))
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_F)
	e2:SetCode(EVENT_SPSUMMON_SUCCESS)
	e2:SetTarget(s.eftg)
	e2:SetOperation(s.efop)
	c:RegisterEffect(e2)
end

function s.gfilter(c,g)
	return c:IsFaceup() and c:IsReleasable() and Era.Gender(c)==g
end
function s.spcheck(sg,e,tp,mg)
	return Duel.GetMZoneCount(tp,sg)>0
		and sg:IsExists(s.gfilter,1,nil,ERA_GENDER_NONE)
		and sg:IsExists(s.gfilter,1,nil,ERA_GENDER_FEMALE)
		and sg:IsExists(s.gfilter,1,nil,ERA_GENDER_MALE)
end
function s.spcon(e,c)
	if c==nil then return true end
	local tp=c:GetControler()
	if Duel.GetActivityCount(tp,ACTIVITY_SPSUMMON)>0 then return false end
	local g=Duel.GetMatchingGroup(function(tc)
		if not (tc:IsFaceup() and tc:IsReleasable()) then return false end
		local gd=Era.Gender(tc)
		return gd==ERA_GENDER_NONE or gd==ERA_GENDER_FEMALE or gd==ERA_GENDER_MALE
	end,tp,LOCATION_MZONE,LOCATION_MZONE,nil)
	return g:CheckSubGroup(s.spcheck,3,3,e,tp)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk,c)
	local g=Duel.GetMatchingGroup(function(tc)
		if not (tc:IsFaceup() and tc:IsReleasable()) then return false end
		local gd=Era.Gender(tc)
		return gd==ERA_GENDER_NONE or gd==ERA_GENDER_FEMALE or gd==ERA_GENDER_MALE
	end,tp,LOCATION_MZONE,LOCATION_MZONE,nil)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE)
	local sg=g:SelectSubGroup(tp,s.spcheck,true,3,3,e,tp)
	if sg then
		sg:KeepAlive()
		e:SetLabelObject(sg)
		return true
	end
	return false
end
function s.spop(e,tp,eg,ep,ev,re,r,rp,c)
	local sg=e:GetLabelObject()
	Duel.Release(sg,REASON_COST)
	sg:DeleteGroup()
end

function s.eftg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetChainLimit(function(re,rp,tp) return rp==tp end)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,PLAYER_ALL,LOCATION_HAND+LOCATION_DECK+LOCATION_EXTRA)
end
function s.ssfilter(c,e,p)
	if not (Era.IsEraCard(c) or Era.IsGendered(c)) then return false end
	if c:IsLocation(LOCATION_EXTRA) then
		return Era.GetLocationCountFromExFree(p,p,nil,c)>0 and c:IsCanBeSpecialSummoned(e,0,p,true,false)
	end
	return Duel.GetLocationCount(p,LOCATION_MZONE)>0 and c:IsCanBeSpecialSummoned(e,0,p,true,false)
end
function s.negcon(e,tp,eg,ep,ev,re,r,rp)
	if rp==tp or not re:IsActiveType(TYPE_MONSTER) then return false end
	local rc=re:GetHandler()
	return rc and rc:IsLocation(LOCATION_MZONE) and Era.IsAroused(rc)
end
function s.negop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.TossCoin(tp,1)==1 then
		Duel.NegateEffect(ev)
	end
end
function s.efop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if Duel.GetFlagEffect(tp,id)==0 then
		Duel.RegisterFlagEffect(tp,id,0,0,1)
		--All monsters on field become Futanari
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_FIELD)
		e1:SetCode(EFFECT_ERA_GENDER)
		e1:SetTargetRange(LOCATION_MZONE,LOCATION_MZONE)
		e1:SetValue(ERA_GENDER_FUTANARI)
		Duel.RegisterEffect(e1,tp)
		--All monsters on field are Aroused
		local e2=Effect.CreateEffect(c)
		e2:SetType(EFFECT_TYPE_FIELD)
		e2:SetCode(EFFECT_ERA_AROUSED)
		e2:SetTargetRange(LOCATION_MZONE,LOCATION_MZONE)
		Duel.RegisterEffect(e2,tp)
		--50% chance to negate opponent's aroused monster effects
		local e3=Effect.CreateEffect(c)
		e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
		e3:SetCode(EVENT_CHAIN_SOLVING)
		e3:SetCondition(s.negcon)
		e3:SetOperation(s.negop)
		Duel.RegisterEffect(e3,tp)
	end
	Era.Trigger(c,"summon",nil,0,c)
	--Both players SS as many ERA or gendered monsters as possible (effects negated)
	for _,p in ipairs({tp,1-tp}) do
		for i=1,5 do
			local g=Duel.GetMatchingGroup(s.ssfilter,p,LOCATION_HAND+LOCATION_DECK+LOCATION_EXTRA,0,nil,e,p)
			if #g==0 then break end
			Duel.Hint(HINT_SELECTMSG,p,HINTMSG_SPSUMMON)
			local tc=g:Select(p,1,1,nil):GetFirst()
			if not tc then break end
			if Era.SpecialSummonStepFromExFree(tc,0,p,p,true,false,POS_FACEUP) then
				local e1=Effect.CreateEffect(c)
				e1:SetType(EFFECT_TYPE_SINGLE)
				e1:SetCode(EFFECT_DISABLE)
				e1:SetReset(RESET_EVENT+RESETS_STANDARD)
				tc:RegisterEffect(e1,true)
				local e2=Effect.CreateEffect(c)
				e2:SetType(EFFECT_TYPE_SINGLE)
				e2:SetCode(EFFECT_DISABLE_EFFECT)
				e2:SetReset(RESET_EVENT+RESETS_STANDARD)
				tc:RegisterEffect(e2,true)
			end
		end
		Duel.SpecialSummonComplete()
	end
	--Cannot Special Summon for rest of turn
	local elock=Effect.CreateEffect(c)
	elock:SetType(EFFECT_TYPE_FIELD)
	elock:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	elock:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	elock:SetTargetRange(1,0)
	elock:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(elock,tp)
end
