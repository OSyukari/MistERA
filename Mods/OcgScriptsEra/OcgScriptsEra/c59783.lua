--カタルシスター・マルファス (59783)
local s,id=c59783,59783
function s.initial_effect(c)
	aux.AddXyzProcedure(c,nil,12,2)
	c:EnableReviveLimit()
	--Alt Xyz Summon: return 2 "Catharsister" Synchros from field/GY to Extra Deck, overlay onto 59780 Martha or 77675029 Karmael (+2 overlay tokens = 3 materials)
	local e0=Effect.CreateEffect(c)
	e0:SetDescription(aux.Stringid(id,0))
	e0:SetType(EFFECT_TYPE_FIELD)
	e0:SetCode(EFFECT_SPSUMMON_PROC)
	e0:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e0:SetRange(LOCATION_EXTRA)
	e0:SetCondition(s.altcon)
	e0:SetTarget(s.alttg)
	e0:SetOperation(s.altop)
	e0:SetValue(SUMMON_TYPE_XYZ)
	c:RegisterEffect(e0)
	--① Detach 1: banish 1 opp field/GY card face-down (ignores immunities; opp cannot respond)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,1))
	e1:SetCategory(CATEGORY_REMOVE)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCountLimit(1,id)
	e1:SetCost(s.rmcost)
	e1:SetTarget(s.rmtg)
	e1:SetOperation(s.rmop)
	c:RegisterEffect(e1)
	--② Extra attacks equal to Evil Spirit Monster S/Ts in your S/T Zone and GY
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_SINGLE)
	e2:SetCode(EFFECT_EXTRA_ATTACK)
	e2:SetValue(s.atkval)
	c:RegisterEffect(e2)
	--③ End of Battle Phase: return to Extra Deck, SS up to 2 "Catharsister" Synchros from Extra Deck/GY in Defense (ignoring Summoning conditions)
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,2))
	e3:SetCategory(CATEGORY_TOEXTRA+CATEGORY_SPECIAL_SUMMON)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e3:SetCode(EVENT_PHASE+PHASE_BATTLE)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1,id+100000)
	e3:SetTarget(s.bptg)
	e3:SetOperation(s.bpop)
	c:RegisterEffect(e3)
end
function s.retfilter(c)
	return c:IsSetCard(SET_CATHARSISTER) and c:IsType(TYPE_SYNCHRO)
		and (c:IsFaceup() or c:IsLocation(LOCATION_GRAVE)) and c:IsAbleToExtraAsCost()
end
function s.ovfilter(c,tp,xyzc)
	return c:IsFaceup() and c:IsCode(59780,77675029) and c:IsCanBeXyzMaterial(xyzc)
		and Duel.GetLocationCountFromEx(tp,tp,c,xyzc)>0
end
function s.altcon(e,c)
	if c==nil then return true end
	local tp=c:GetControler()
	return Duel.IsExistingMatchingCard(s.retfilter,tp,LOCATION_MZONE+LOCATION_GRAVE,0,2,nil)
		and Duel.IsExistingMatchingCard(s.ovfilter,tp,LOCATION_MZONE,0,1,nil,tp,c)
end
function s.alttg(e,tp,eg,ep,ev,re,r,rp,chk,c)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local rg=Duel.SelectMatchingCard(tp,s.retfilter,tp,LOCATION_MZONE+LOCATION_GRAVE,0,2,2,nil)
	if not rg or #rg<2 then return false end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_XMATERIAL)
	local og=Duel.SelectMatchingCard(tp,s.ovfilter,tp,LOCATION_MZONE,0,1,1,rg,tp,c)
	if not og or #og<1 then return false end
	local mat=rg:Clone()
	mat:Merge(og)
	mat:KeepAlive()
	e:SetLabelObject(mat)
	return true
end
function s.altop(e,tp,eg,ep,ev,re,r,rp,c)
	local mat=e:GetLabelObject()
	local og=mat:Filter(function(tc) return tc:IsLocation(LOCATION_MZONE) and tc:IsCode(59780,77675029) end,nil)
	local rg=mat:Clone()
	rg:Sub(og)
	local mc=og:GetFirst()
	--Pass all 3 to SetMaterial so Era.InstallMaterialEvents detects Martha + Elistella + Sophirene
	c:SetMaterial(mat)
	Duel.SendtoDeck(rg,nil,SEQ_DECKSHUFFLE,REASON_COST)
	local mg=mc:GetOverlayGroup()
	if #mg>0 then Duel.Overlay(c,mg) end
	Duel.Overlay(c,og)
	--Add 2 overlay tokens representing the 2 returned Catharsisters (3 total materials)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	e1:SetOperation(function(ev_e,ev_tp)
		Era.AddXyzMaterial(ev_e:GetHandler(),ev_tp,2)
		ev_e:Reset()
	end)
	e1:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TOFIELD)
	c:RegisterEffect(e1)
	mat:DeleteGroup()
end
function s.rmcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():CheckRemoveOverlayCard(tp,1,REASON_COST) end
	e:GetHandler():RemoveOverlayCard(tp,1,1,REASON_COST)
end
function s.rmtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetFieldGroupCount(tp,0,LOCATION_ONFIELD+LOCATION_GRAVE)>0 end
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,nil,1,1-tp,LOCATION_ONFIELD+LOCATION_GRAVE)
	Duel.SetChainLimit(aux.FALSE)
end
function s.rmop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g=Duel.SelectMatchingCard(tp,aux.TRUE,tp,0,LOCATION_ONFIELD+LOCATION_GRAVE,1,1,nil)
	if #g>0 then
		Duel.HintSelection(g)
		Duel.Remove(g,POS_FACEDOWN,REASON_RULE)
	end
end
function s.atkval(e,c)
	return Duel.GetMatchingGroupCount(function(tc)
		return Era.IsEvilSpiritMonsterST(tc) and (tc:IsLocation(LOCATION_GRAVE) or tc:IsFaceup())
	end,c:GetControler(),LOCATION_SZONE+LOCATION_GRAVE,0,nil)
end
function s.bpfilter(c,e,tp,mc)
	return c:IsSetCard(SET_CATHARSISTER) and c:IsType(TYPE_SYNCHRO)
		and c:IsCanBeSpecialSummoned(e,0,tp,true,false,POS_FACEUP_DEFENSE)
		and (c:IsLocation(LOCATION_GRAVE) and Duel.GetMZoneCount(tp,mc)>0
			or c:IsLocation(LOCATION_EXTRA) and Duel.GetLocationCountFromEx(tp,tp,mc,c)>0)
end
function s.bptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToExtra()
		and Duel.IsExistingMatchingCard(s.bpfilter,tp,LOCATION_EXTRA+LOCATION_GRAVE,0,1,nil,e,tp,c) end
	Duel.SetOperationInfo(0,CATEGORY_TOEXTRA,c,1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA+LOCATION_GRAVE)
	Duel.SetChainLimit(aux.FALSE)
end
function s.bpop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or Duel.SendtoDeck(c,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)==0 then return end
	for i=1,2 do
		local g=Duel.GetMatchingGroup(aux.NecroValleyFilter(function(tc)
			return tc:IsSetCard(SET_CATHARSISTER) and tc:IsType(TYPE_SYNCHRO)
				and tc:IsCanBeSpecialSummoned(e,0,tp,true,false,POS_FACEUP_DEFENSE)
				and (tc:IsLocation(LOCATION_GRAVE) and Duel.GetLocationCount(tp,LOCATION_MZONE)>0
					or tc:IsLocation(LOCATION_EXTRA) and Duel.GetLocationCountFromEx(tp,tp,nil,tc)>0)
		end),tp,LOCATION_EXTRA+LOCATION_GRAVE,0,nil)
		if #g==0 then break end
		if i==2 and not Duel.SelectYesNo(tp,aux.Stringid(id,3)) then break end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local sg=g:Select(tp,1,1,nil)
		Duel.SpecialSummon(sg,0,tp,tp,true,false,POS_FACEUP_DEFENSE)
	end
end
