-- 79923 High-Leg.alc (ハイレグ.alc)
local s,id=GetID()
local SET_DOT_ALC=SET_DOT_ALC or 0xe3b
local SET_ALIVE=SET_ALIVE or 0xe15
local function isEra(c) return Era.IsEraCard(c) or c:IsSetCard(SET_DOT_ALC) end

function s.initial_effect(c)
	-- ① Activate: SS 1 female Cyberse monster from Extra Deck or GY, and equip with this card
	local e0=Effect.CreateEffect(c)
	e0:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_EQUIP)
	e0:SetType(EFFECT_TYPE_ACTIVATE)
	e0:SetCode(EVENT_FREE_CHAIN)
	e0:SetCountLimit(1,id)
	e0:SetTarget(s.sptg)
	e0:SetOperation(s.spop)
	c:RegisterEffect(e0)
	local limit=Effect.CreateEffect(c)
	limit:SetType(EFFECT_TYPE_SINGLE)
	limit:SetCode(EFFECT_EQUIP_LIMIT)
	limit:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	limit:SetValue(function(_,tc) return s.female(tc) end)
	c:RegisterEffect(limit)
	-- ② Equipped monster cannot be used as Fusion/Synchro/Xyz/Link material; if non-"E.R.A", negate its effects
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_EQUIP)
	e1:SetCode(EFFECT_CANNOT_BE_FUSION_MATERIAL)
	e1:SetValue(1)
	c:RegisterEffect(e1)
	local e1b=e1:Clone()
	e1b:SetCode(EFFECT_CANNOT_BE_SYNCHRO_MATERIAL)
	c:RegisterEffect(e1b)
	local e1c=e1:Clone()
	e1c:SetCode(EFFECT_CANNOT_BE_XYZ_MATERIAL)
	c:RegisterEffect(e1c)
	local e1d=e1:Clone()
	e1d:SetCode(EFFECT_CANNOT_BE_LINK_MATERIAL)
	c:RegisterEffect(e1d)
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_EQUIP)
	e2:SetCode(EFFECT_DISABLE)
	e2:SetCondition(s.discon)
	c:RegisterEffect(e2)
	-- ③ Start of Battle Phase: opponent loses 200 LP per "E.R.A" card in your S/T Zone, and you gain the same
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,0))
	e3:SetCategory(CATEGORY_RECOVER)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e3:SetCode(EVENT_PHASE+PHASE_BATTLE_START)
	e3:SetRange(LOCATION_SZONE)
	e3:SetCountLimit(1)
	e3:SetTarget(s.lptg)
	e3:SetOperation(s.lpop)
	c:RegisterEffect(e3)
end

function s.female(c)
	return c:IsFaceup() and Era.IsFemale(c)
end

function s.affinity(c)
	return c:IsFaceup() and (c:IsSetCard(SET_DOT_ALC) or c:IsSetCard(SET_ALIVE))
end

function s.spfilter(c,e,tp)
	if not (c:IsRace(RACE_CYBERSE) and Era.IsFemale(c) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)) then
		return false
	end
	if c:IsLocation(LOCATION_EXTRA) then
		return Duel.GetLocationCountFromEx(tp,tp,nil,c)>0
	end
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
end

function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		return Duel.IsExistingMatchingCard(s.spfilter,tp,LOCATION_EXTRA+LOCATION_GRAVE,0,1,nil,e,tp)
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA+LOCATION_GRAVE)
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,e:GetHandler(),1,0,0)
end

function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local tc=Duel.SelectMatchingCard(tp,s.spfilter,tp,LOCATION_EXTRA+LOCATION_GRAVE,0,1,1,nil,e,tp):GetFirst()
	if not tc then return end
	local fromEx=tc:IsLocation(LOCATION_EXTRA)
	if Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)>0 then
		if fromEx then
			local rating=tc:IsType(TYPE_LINK) and tc:GetLink() or (tc:IsType(TYPE_XYZ) and tc:GetRank() or tc:GetLevel())
			if rating>0 then
				Duel.SetLP(tp,math.max(0,Duel.GetLP(tp)-rating*1000))
			end
		end
		if c:IsRelateToEffect(e) and Duel.Equip(tp,c,tc) then
			if s.affinity(tc) then
				Era.Trigger(c,"equip_affinity",tc,50)
			else
				Era.Trigger(c,"equip",tc,150)
			end
		end
	end
end

function s.discon(e)
	local ec=e:GetHandler():GetEquipTarget()
	return ec and not isEra(ec)
end

function s.erastfilter(c)
	return c:IsFaceup() and isEra(c)
end

function s.lptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local cnt=Duel.GetMatchingGroupCount(s.erastfilter,tp,LOCATION_SZONE,0,nil)
	if chk==0 then return cnt>0 end
	Duel.SetOperationInfo(0,CATEGORY_RECOVER,nil,0,tp,cnt*200)
end

function s.lpop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	local cnt=Duel.GetMatchingGroupCount(s.erastfilter,tp,LOCATION_SZONE,0,nil)
	if cnt>0 then
		local val=cnt*200
		Duel.SetLP(1-tp,math.max(0,Duel.GetLP(1-tp)-val))
		Duel.Recover(tp,val,REASON_EFFECT)
	end
end
